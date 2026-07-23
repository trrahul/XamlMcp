using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace XamlMcp.Maui.Tests.Packaging;

public sealed class MauiBuildTransitiveTargetsTests
{
    [Fact]
    public async Task Target_Should_Generate_A_Sorted_Self_Excluding_Manifest_Without_Rewriting_It()
    {
        var directory = Directory.CreateTempSubdirectory("xamlmcp-maui-assets-");
        try
        {
            var targets = Path.Combine(RepoRoot(), "src", "XamlMcp.Maui", "buildTransitive", "XamlMcp.Maui.targets");
            Directory.CreateDirectory(Path.Combine(directory.FullName, "fallback"));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "a.txt"), "a");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "z.txt"), "z");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "fallback", "implicit.txt"), "implicit");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Consumer.csproj"), $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <IntermediateOutputPath>obj\</IntermediateOutputPath>
                  </PropertyGroup>
                  <ItemGroup>
                    <MauiAsset Include="z.txt" LogicalName="zeta/z.txt" />
                    <MauiAsset Include="a.txt" LogicalName="alpha/a.txt" />
                    <MauiAsset Include="fallback\implicit.txt" />
                    <MauiAsset Include="ignored.txt" LogicalName="xamlmcp/maui-assets.json" />
                  </ItemGroup>
                  <Import Project="{{targets}}" />
                  <Target Name="Build" DependsOnTargets="XamlMcpGenerateMauiAssetManifest" />
                </Project>
                """);

            await RunAsync(
                directory.FullName,
                "dotnet",
                "msbuild",
                "-t:XamlMcpGenerateMauiAssetManifest",
                "-p:Configuration=Debug");
            var manifest = Directory.GetFiles(
                Path.Combine(directory.FullName, "obj"),
                "maui-assets.json",
                SearchOption.AllDirectories).Single();
            var firstWrite = File.GetLastWriteTimeUtc(manifest);
            await Task.Delay(1100);
            await RunAsync(
                directory.FullName,
                "dotnet",
                "msbuild",
                "-t:XamlMcpGenerateMauiAssetManifest",
                "-p:Configuration=Debug");

            using var json = JsonDocument.Parse(await File.ReadAllBytesAsync(manifest));
            Assert.Equal(["alpha/a.txt", "fallback/implicit.txt", "zeta/z.txt"], json.RootElement.GetProperty("assets")
                .EnumerateArray().Select(value => value.GetString()));
            Assert.DoesNotContain("xamlmcp/maui-assets.json", await File.ReadAllTextAsync(manifest));
            Assert.Equal(firstWrite, File.GetLastWriteTimeUtc(manifest));

            await Task.Delay(1100);
            var project = Path.Combine(directory.FullName, "Consumer.csproj");
            var projectText = await File.ReadAllTextAsync(project);
            await File.WriteAllTextAsync(project, projectText.Replace(
                "alpha/a.txt", "alpha/renamed.txt", StringComparison.Ordinal));
            await RunAsync(
                directory.FullName,
                "dotnet",
                "msbuild",
                "-t:XamlMcpGenerateMauiAssetManifest",
                "-p:Configuration=Debug");

            using var renamedJson = JsonDocument.Parse(await File.ReadAllBytesAsync(manifest));
            Assert.Equal(["alpha/renamed.txt", "fallback/implicit.txt", "zeta/z.txt"], renamedJson.RootElement
                .GetProperty("assets").EnumerateArray().Select(value => value.GetString()));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Android_Floor_Target_Should_Reject_23_And_Accept_24()
    {
        var directory = Directory.CreateTempSubdirectory("xamlmcp-maui-floor-");
        try
        {
            var targets = Path.Combine(RepoRoot(), "src", "XamlMcp.Maui", "buildTransitive", "XamlMcp.Maui.targets");
            var project = Path.Combine(directory.FullName, "Consumer.csproj");
            await File.WriteAllTextAsync(project, $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0-android</TargetFramework>
                    <SupportedOSPlatformVersion>23.0</SupportedOSPlatformVersion>
                  </PropertyGroup>
                  <Import Project="{{targets}}" />
                </Project>
                """);

            var failure = await RunAsync(
                directory.FullName,
                "dotnet",
                ["msbuild", "-t:XamlMcpValidateAndroidFloor"],
                expectSuccess: false);
            Assert.Contains("SupportedOSPlatformVersion", failure, StringComparison.Ordinal);
            Assert.Contains("24.0", failure, StringComparison.Ordinal);

            var text = await File.ReadAllTextAsync(project);
            await File.WriteAllTextAsync(project, text.Replace(">23.0<", ">24.0<", StringComparison.Ordinal));
            await RunAsync(directory.FullName, "dotnet", "msbuild", "-t:XamlMcpValidateAndroidFloor");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task<string> RunAsync(
        string directory,
        string fileName,
        params string[] arguments)
        => await RunAsync(directory, fileName, arguments, expectSuccess: true);

    private static async Task<string> RunAsync(
        string directory,
        string fileName,
        string[] arguments,
        bool expectSuccess)
    {
        var start = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
        var output = await process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if ((process.ExitCode == 0) != expectSuccess)
        {
            throw new Xunit.Sdk.XunitException($"Unexpected exit {process.ExitCode}:\n{output}\n{error}");
        }
        return output + error;
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Could not locate XamlMcp.slnx.");
    }
}
