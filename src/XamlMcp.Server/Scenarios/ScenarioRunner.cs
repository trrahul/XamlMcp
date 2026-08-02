using System.Diagnostics;

namespace XamlMcp.Server.Scenarios;

internal sealed class ScenarioRunner(IScenarioToolClient client, string? artifactDirectory = null)
{
    public async Task<ScenarioReport> ExecuteAsync(
        ScenarioDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.SchemaVersion != 1 || string.IsNullOrWhiteSpace(document.Name)
            || document.Steps.Count == 0)
        {
            throw new ArgumentException("Scenario schemaVersion must be 1 and name/steps are required.");
        }

        var started = DateTime.UtcNow;
        var total = Stopwatch.StartNew();
        var reports = new List<ScenarioStepReport>(document.Steps.Count);
        foreach (var step in document.Steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(step.Id) || string.IsNullOrWhiteSpace(step.Tool))
            {
                throw new ArgumentException("Every scenario step requires id and tool.");
            }

            var timer = Stopwatch.StartNew();
            var result = await client.CallAsync(step.Tool, step.Arguments, cancellationToken)
                .ConfigureAwait(false);
            timer.Stop();
            var expected = step.Expect;
            var succeeded = (expected is null || expected.IsError == result.IsError)
                && (expected?.Contains is null
                    || result.Text.Contains(expected.Contains, StringComparison.Ordinal));
            var artifacts = await WriteImagesAsync(step.Id, result.Images, cancellationToken)
                .ConfigureAwait(false);
            reports.Add(new ScenarioStepReport(
                step.Id,
                step.Tool,
                succeeded,
                result.IsError,
                ErrorCode(result),
                timer.Elapsed.TotalMilliseconds,
                Bound(result.Text),
                artifacts,
                Digest(result.Text)));
            if (!succeeded)
            {
                break;
            }
        }
        total.Stop();
        return new ScenarioReport(
            1,
            document.Name,
            reports.Count == document.Steps.Count && reports.All(step => step.Succeeded),
            started,
            total.Elapsed.TotalMilliseconds,
            reports);
    }

    private static string? ErrorCode(ScenarioToolResult result)
    {
        if (!result.IsError)
        {
            return null;
        }
        var separator = result.Text.IndexOf(':');
        return separator is > 0 and <= 64 ? result.Text[..separator] : "tool-error";
    }

    private static string Bound(string text)
        => text.Length <= 64 * 1024 ? text : text[..(64 * 1024)];

    private static System.Text.Json.JsonElement? Digest(string text)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(text);
            return document.RootElement.TryGetProperty("digest", out var digest)
                ? digest.Clone()
                : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private async Task<IReadOnlyList<string>> WriteImagesAsync(
        string stepId,
        IReadOnlyList<ScenarioImage> images,
        CancellationToken cancellationToken)
    {
        if (images.Count == 0 || artifactDirectory is null)
        {
            return [];
        }
        Directory.CreateDirectory(artifactDirectory);
        var safeId = string.Concat(stepId.Select(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
        var paths = new List<string>(images.Count);
        for (var index = 0; index < images.Count; index++)
        {
            var extension = images[index].MimeType == "image/jpeg" ? ".jpg" : ".png";
            var fileName = $"{safeId}-{index + 1}{extension}";
            await File.WriteAllBytesAsync(
                Path.Combine(artifactDirectory, fileName),
                images[index].Data,
                cancellationToken).ConfigureAwait(false);
            paths.Add(fileName);
        }
        return paths;
    }
}
