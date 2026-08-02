using Xunit;

namespace XamlMcp.Wpf.Tests.Live;

public sealed class WpfInvokeEvidenceTests
{
    [Fact]
    public void Failure_Evidence_Should_Be_Bounded_And_Redacted()
    {
        var evidence = new WpfInvokeEvidence(
            "run-1",
            42,
            7,
            "before-props -> action -> after-props",
            11,
            12,
            DateTime.UnixEpoch,
            DateTime.UnixEpoch.AddMilliseconds(5),
            "secret-token" + new string('x', 80 * 1024),
            "0",
            "0");

        var formatted = evidence.Format(["secret-token", "secret-pipe"]);

        Assert.True(formatted.Length <= WpfInvokeEvidence.MaximumFormattedCharacters);
        Assert.DoesNotContain("secret-token", formatted, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-pipe", formatted, StringComparison.Ordinal);
        Assert.Contains("\"runId\":\"run-1\"", formatted, StringComparison.Ordinal);
    }
}
