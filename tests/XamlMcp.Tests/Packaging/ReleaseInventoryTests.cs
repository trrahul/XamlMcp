using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace XamlMcp.Tests.Packaging;

public sealed class ReleaseInventoryTests
{
    [Fact]
    public void Release_Automation_Should_Remain_Local()
    {
        var root = RepoRoot();
        var workflows = Path.Combine(root, ".github", "workflows");
        if (Directory.Exists(workflows))
        {
            Assert.Empty(Directory.EnumerateFiles(
                workflows, "*", SearchOption.AllDirectories));
        }
        var release = File.ReadAllText(Path.Combine(
            root, "eng", "release", "Invoke-LocalPreview.ps1"));
        Assert.Contains("Invoke-ReleaseTestMatrix", release, StringComparison.Ordinal);
        Assert.Contains("Invoke-ReleasePack", release, StringComparison.Ordinal);
        Assert.Contains("Invoke-ReleaseConsumers", release, StringComparison.Ordinal);
        Assert.Contains("Write-ReleaseChecksums", release, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_Stress_Harness_Should_Keep_All_Three_Diagnostic_Scopes()
    {
        var script = File.ReadAllText(Path.Combine(
            RepoRoot(), "eng", "test", "Invoke-WpfInvokeStress.ps1"));

        Assert.Contains("Isolated", script, StringComparison.Ordinal);
        Assert.Contains("Project", script, StringComparison.Ordinal);
        Assert.Contains("SolutionLoad", script, StringComparison.Ordinal);
        Assert.Contains("XAMLMCP_WPF_INVOKE_SETTLE_MS", script, StringComparison.Ordinal);
        Assert.Contains("'-c', 'Debug'", script, StringComparison.Ordinal);
        Assert.Contains("result.json", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Performance_Baseline_Harness_Should_Require_Five_Stable_Runs()
    {
        var script = File.ReadAllText(Path.Combine(
            RepoRoot(), "eng", "performance", "Invoke-PerformanceBaseline.ps1"));

        Assert.Contains("[ValidateRange(5, 20)]", script, StringComparison.Ordinal);
        Assert.Contains("coefficientOfVariationPercent", script, StringComparison.Ordinal);
        Assert.Contains("MaximumCvPercent", script, StringComparison.Ordinal);
        Assert.Contains("SharedBoundedCapture", script, StringComparison.Ordinal);
        Assert.Contains("result.json", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_Package_Consumer_Should_Compile_Xaml_Source_Metadata()
    {
        var root = RepoRoot();
        var project = File.ReadAllText(Path.Combine(
            root, "tests", "AvaloniaAttachProbe", "AvaloniaAttachProbe.csproj"));

        Assert.Contains("<AvaloniaXamlCreateSourceInfo>true</AvaloniaXamlCreateSourceInfo>",
            project, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(
            root, "tests", "AvaloniaAttachProbe", "MainWindow.axaml")));
        var proof = File.ReadAllText(Path.Combine(
            root, "tests", "AvaloniaAttachProbe", "run-consumer-proof.ps1"));
        Assert.Contains("check.json", proof, StringComparison.Ordinal);
        Assert.Contains("'check', '--pid'", proof, StringComparison.Ordinal);
        Assert.Contains("avalonia-package-release.json", proof, StringComparison.Ordinal);
        Assert.Contains("scenario.json", proof, StringComparison.Ordinal);
    }

    [Fact]
    public void Consumer_Proofs_Should_Accept_The_Orchestrated_SemVer_Without_Pinning_A_Preview()
    {
        var root = RepoRoot();
        var scripts = new[]
        {
            "AvaloniaAttachProbe",
            "WpfAttachProbe",
            "WinUiAttachProbe",
            "MauiWindowsAttachProbe",
            "MauiAndroidAttachProbe",
        };

        foreach (var directory in scripts)
        {
            var script = File.ReadAllText(Path.Combine(
                root, "tests", directory, "run-consumer-proof.ps1"));
            Assert.DoesNotContain("preview.1", script, StringComparison.Ordinal);
            Assert.DoesNotContain("preview.2", script, StringComparison.Ordinal);
            Assert.DoesNotContain("preview\\.1", script, StringComparison.Ordinal);
            Assert.DoesNotContain("preview\\.2", script, StringComparison.Ordinal);
            Assert.Contains(
                "^\\d+\\.\\d+\\.\\d+(?:-[0-9A-Za-z.-]+)?$",
                script,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Release_Inventory_Should_Match_Every_Packable_Source_Project()
    {
        var root = RepoRoot();
        using var document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(root, "eng", "release-packages.json")));
        var packages = document.RootElement.GetProperty("packages").EnumerateArray()
            .Select(item => (
                Id: item.GetProperty("id").GetString()!,
                Project: item.GetProperty("project").GetString()!))
            .ToArray();

        var declared = Directory.GetFiles(Path.Combine(root, "src"), "*.csproj",
                SearchOption.AllDirectories)
            .Where(path => XDocument.Load(path).Descendants("IsPackable")
                .Any(value => value.Value == "true"))
            .Select(path => (
                Id: Path.GetFileNameWithoutExtension(path),
                Project: Path.GetRelativePath(root, path).Replace('\\', '/')))
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(8, packages.Length);
        Assert.Equal(declared, packages.OrderBy(item => item.Id, StringComparer.Ordinal));
        Assert.Equal(packages.Length, packages.Select(item => item.Id).Distinct().Count());
    }

    [Fact]
    public void Release_Sdk_Policy_Should_Be_Run_Local()
    {
        var root = RepoRoot();
        Assert.False(File.Exists(Path.Combine(root, "global.json")));
        using var document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(root, "eng", "release-packages.json")));
        var sdk = document.RootElement.GetProperty("sdk");
        Assert.Equal("10.0.301", sdk.GetProperty("version").GetString());
        Assert.Equal("latestPatch", sdk.GetProperty("rollForward").GetString());
        Assert.False(sdk.GetProperty("allowPrerelease").GetBoolean());
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate XamlMcp.slnx.");
    }
}
