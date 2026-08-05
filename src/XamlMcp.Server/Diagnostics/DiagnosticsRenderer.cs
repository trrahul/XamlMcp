using System.Text.Json;
using System.Text.RegularExpressions;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Diagnostics;

internal static partial class DiagnosticsRenderer
{
    public static async Task WriteAsync(
        DiagnosticsReport report,
        bool json,
        IReadOnlyList<string> sensitiveValues,
        TextWriter output)
    {
        var safe = report with
        {
            Checks = report.Checks.Select(check => check with
            {
                Message = Redact(check.Message, sensitiveValues),
                Remediation = check.Remediation is null
                    ? null
                    : Redact(check.Remediation, sensitiveValues),
            }).ToArray(),
        };
        if (json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(safe, InspectorJson.Options))
                .ConfigureAwait(false);
            return;
        }

        foreach (var check in safe.Checks)
        {
            await output.WriteLineAsync($"[{Label(check.State)}] {check.Id}: {check.Message}")
                .ConfigureAwait(false);
            if (check.Remediation is not null)
            {
                await output.WriteLineAsync($"  {check.Remediation}").ConfigureAwait(false);
            }
        }
    }

    private static string Redact(string value, IReadOnlyList<string> sensitiveValues)
    {
        var safe = value;
        foreach (var sensitive in sensitiveValues.Where(item => !string.IsNullOrWhiteSpace(item)))
        {
            safe = safe.Replace(sensitive, "[redacted]", StringComparison.OrdinalIgnoreCase);
        }
        safe = WindowsPath().Replace(safe, "[redacted-path]");
        safe = TokenOrPipe().Replace(safe, "$1 [redacted]");
        return safe;
    }

    private static string Label(DiagnosticsState state) => state switch
    {
        DiagnosticsState.Pass => "PASS",
        DiagnosticsState.Warning => "WARN",
        _ => "FAIL",
    };

    [GeneratedRegex(@"(?i)\b[A-Z]:\\[^\r\n\""']+")]
    private static partial Regex WindowsPath();

    [GeneratedRegex(@"(?i)\b(token|pipe)(?:\s+|\s*[:=]\s*)[^\s,;]+")]
    private static partial Regex TokenOrPipe();
}
