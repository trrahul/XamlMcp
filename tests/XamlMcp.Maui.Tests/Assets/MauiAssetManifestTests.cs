using System.Text;
using XamlMcp.Maui.Assets;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Assets;

public sealed class MauiAssetManifestTests
{
    [Fact]
    public void Create_Should_Normalize_Sort_And_Exclude_The_Reserved_Manifest()
    {
        var manifest = MauiAssetManifest.Create(
            [@"zeta\file.txt", MauiAssetManifest.ReservedLogicalName, "alpha/a.json"]);

        Assert.Equal(["alpha/a.json", "zeta/file.txt"], manifest.Assets);
        Assert.Equal(1, manifest.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/rooted.txt")]
    [InlineData("../secret.txt")]
    [InlineData("folder/./file.txt")]
    [InlineData("folder//file.txt")]
    [InlineData("folder/")]
    public void Create_Should_Reject_Invalid_Logical_Names(string name)
    {
        var exception = Assert.Throws<InspectorRpcException>(() => MauiAssetManifest.Create([name]));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Fact]
    public void Create_Should_Reject_Normalized_Duplicates()
    {
        var exception = Assert.Throws<InspectorRpcException>(() =>
            MauiAssetManifest.Create([@"folder\file.txt", "folder/file.txt"]));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Fact]
    public void Create_Should_Enforce_The_Asset_Count_Cap()
    {
        var names = Enumerable.Range(0, MauiAssetManifest.MaximumAssets + 1)
            .Select(index => $"asset-{index}.txt");

        var exception = Assert.Throws<InspectorRpcException>(() => MauiAssetManifest.Create(names));

        Assert.Equal(InspectorErrorCode.TooLarge, exception.Code);
    }

    [Fact]
    public async Task Read_Should_Reject_An_Unsupported_Schema_And_Accept_Stable_Json()
    {
        var json = MauiAssetManifest.Create(["b.txt", "a.txt"]).ToJsonBytes();

        var parsed = await MauiAssetManifest.ReadAsync(new MemoryStream(json), CancellationToken.None);
        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            MauiAssetManifest.ReadAsync(
                new MemoryStream(Encoding.UTF8.GetBytes("{\"version\":2,\"assets\":[]}")),
                CancellationToken.None));

        Assert.Equal(["a.txt", "b.txt"], parsed.Assets);
        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }
}
