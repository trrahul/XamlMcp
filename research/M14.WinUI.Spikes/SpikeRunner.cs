using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.UI.Xaml;

namespace M14.WinUI.Spikes;

internal sealed class SpikeRunner(IEnumerable<ISpikeCase> cases)
{
    private static readonly TimeSpan CaseTimeout = TimeSpan.FromSeconds(15);
    private readonly IReadOnlyDictionary<string, ISpikeCase> _cases = cases.ToDictionary(
        spikeCase => spikeCase.Id,
        StringComparer.Ordinal);

    public async Task<int> RunAsync(
        string caseId,
        SpikeContext context,
        string outputPath,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        string? error = null;
        var passed = false;

        try
        {
            if (!_cases.TryGetValue(caseId, out var spikeCase))
            {
                throw new InvalidOperationException($"Unknown spike case '{caseId}'.");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CaseTimeout);
            await spikeCase.RunAsync(context, timeout.Token);
            passed = true;
        }
        catch (Exception exception)
        {
            error = $"{exception.GetType().Name}: {exception.Message}";
        }
        finally
        {
            stopwatch.Stop();
        }

        var result = new SpikeResult(
            caseId,
            passed,
            GetAssemblyMetadata("WindowsAppSdkPackageVersion"),
            typeof(Application).Assembly.GetName().Version?.ToString() ?? "unknown",
            Environment.OSVersion.Version.Build,
            context.DeploymentMode,
            stopwatch.ElapsedMilliseconds,
            error);

        var fullPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllTextAsync(
            fullPath,
            JsonSerializer.Serialize(result, JsonOptions) + Environment.NewLine,
            cancellationToken);

        return passed ? 0 : 1;
    }

    private static string GetAssemblyMetadata(string key) =>
        typeof(SpikeRunner).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => string.Equals(attribute.Key, key, StringComparison.Ordinal))
            .Value!;

    private static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private sealed record SpikeResult(
        string CaseId,
        bool Passed,
        string WindowsAppSdkPackageVersion,
        string WinUiAssemblyVersion,
        int OsBuild,
        string DeploymentMode,
        long ElapsedMilliseconds,
        string? Error);
}
