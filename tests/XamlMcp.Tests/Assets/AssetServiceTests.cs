using System.Text;
using XamlMcp.Avalonia.Assets;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Assets;

public class AssetServiceTests
{
    [Fact]
    public async Task Calling_GetAssets_Should_List_The_Embedded_Fixture()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var service = new AssetService();
            return service.GetAssets();
        });

        Assert.Contains("avares://XamlMcp.Tests/Assets/fixture.txt", result.Assets);
    }

    [Fact]
    public async Task Calling_OpenAsset_Should_Return_Bytes_And_ContentType()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var service = new AssetService();
            return service.OpenAsset(new OpenAssetRequest
            {
                Uri = "avares://XamlMcp.Tests/Assets/fixture.txt",
            });
        });

        Assert.Equal("text/plain", result.ContentType);
        Assert.Equal("xamlmcp-tests-fixture", Encoding.UTF8.GetString(result.Data));
        Assert.Equal(result.Data.Length, result.Length);
    }

    [Fact]
    public async Task Calling_OpenAsset_Over_The_Cap_Should_Report_Too_Large()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var service = new AssetService();
            return Record.Exception(() => service.OpenAsset(new OpenAssetRequest
            {
                Uri = "avares://XamlMcp.Tests/Assets/fixture.txt",
                MaxBytes = 4,
            }));
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.TooLarge, rpcException.Code);
    }

    [Fact]
    public async Task Calling_OpenAsset_With_A_Resm_Uri_Should_Report_Invalid_Query()
    {
        // The loader also serves legacy resm: manifest resources; the advertised surface is
        // avares-only (design §7), so any other scheme must be rejected up front.
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var service = new AssetService();
            return Record.Exception(() => service.OpenAsset(new OpenAssetRequest
            {
                Uri = "resm:XamlMcp.Tests.Assets.embedded.txt?assembly=XamlMcp.Tests",
            }));
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
        Assert.Contains("avares", rpcException.Message);
    }

    [Fact]
    public async Task Calling_OpenAsset_With_Negative_MaxBytes_Should_Report_Invalid_Query()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var service = new AssetService();
            return Record.Exception(() => service.OpenAsset(new OpenAssetRequest
            {
                Uri = "avares://XamlMcp.Tests/Assets/fixture.txt",
                MaxBytes = -5,
            }));
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
    }

    [Fact]
    public async Task Calling_OpenAsset_With_An_Unknown_Uri_Should_Report_Invalid_Query()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var service = new AssetService();
            return Record.Exception(() => service.OpenAsset(new OpenAssetRequest
            {
                Uri = "avares://XamlMcp.Tests/Assets/does-not-exist.txt",
            }));
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
    }
}
