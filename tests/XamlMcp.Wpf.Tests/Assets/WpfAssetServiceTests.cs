using System.IO;
using System.Reflection;
using System.Text;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Assets;
using Xunit;

namespace XamlMcp.Wpf.Tests.Assets;

public sealed class WpfAssetServiceTests
{
    [Fact]
    public void GetAssets_Should_Enumerate_Sorted_Component_Pack_Uris_And_Project_Baml_To_Xaml()
    {
        var service = CreateService(static _ => new MemoryStream([1]));

        var result = service.GetAssets();

        Assert.Equal(result.Assets.Order(StringComparer.Ordinal), result.Assets);
        Assert.Contains(result.Assets, uri => uri.EndsWith(
            "/XamlMcp.Wpf.Tests;component/assets/fixture.txt",
            StringComparison.Ordinal));
        Assert.Contains(result.Assets, uri => uri.EndsWith(
            "/XamlMcp.Wpf.Tests;component/assets/compiled-page.xaml",
            StringComparison.Ordinal));
        Assert.DoesNotContain(result.Assets, uri => uri.EndsWith(".baml", StringComparison.Ordinal));
    }

    [Fact]
    public void OpenAsset_Should_Require_An_Enumerated_Id_Infer_Content_Type_And_Probe_One_Byte_Over()
    {
        var payload = Encoding.UTF8.GetBytes("fixture");
        var service = CreateService(_ => new MemoryStream(payload, writable: false));
        var uri = Assert.Single(
            service.GetAssets().Assets,
            asset => asset.EndsWith("fixture.txt", StringComparison.Ordinal));

        var opened = service.OpenAsset(new OpenAssetRequest { Uri = uri, MaxBytes = payload.Length });

        Assert.Equal(uri, opened.Uri);
        Assert.Equal("text/plain", opened.ContentType);
        Assert.Equal(payload.Length, opened.Length);
        Assert.Equal(payload, opened.Data);

        AssertCode(InspectorErrorCode.TooLarge, () => service.OpenAsset(
            new OpenAssetRequest { Uri = uri, MaxBytes = payload.Length - 1 }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = "file:///C:/secret.txt" }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = "https://example.test/remote.txt" }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest
            {
                Uri = "pack://application:,,,/XamlMcp.Wpf.Tests;component/not-enumerated.txt",
            }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = uri, MaxBytes = -1 }));

        var compiledPage = Assert.Single(
            service.GetAssets().Assets,
            asset => asset.EndsWith("compiled-page.xaml", StringComparison.Ordinal));
        Assert.Equal(
            "application/octet-stream",
            service.OpenAsset(new OpenAssetRequest { Uri = compiledPage }).ContentType);
    }

    [Fact]
    public void OpenAsset_Should_Reject_A_Disappeared_Enumerated_Resource()
    {
        var service = CreateService(static _ => null);
        var uri = Assert.Single(
            service.GetAssets().Assets,
            asset => asset.EndsWith("fixture.txt", StringComparison.Ordinal));

        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = uri }));
    }

    [Fact]
    public void OpenAsset_Should_Require_GetAssets_And_Not_Reenumerate_Issued_Identifiers()
    {
        var enumerations = 0;
        var payload = Encoding.UTF8.GetBytes("fixture");
        var service = new WpfAssetService(
            typeof(WpfAssetService).Assembly,
            () =>
            {
                enumerations++;
                return [typeof(WpfAssetServiceTests).Assembly];
            },
            _ => new MemoryStream(payload, writable: false));
        const string expectedUri =
            "pack://application:,,,/XamlMcp.Wpf.Tests;component/assets/fixture.txt";

        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = expectedUri }));

        var uri = Assert.Single(
            service.GetAssets().Assets,
            asset => asset.EndsWith("fixture.txt", StringComparison.Ordinal));
        Assert.Equal(1, enumerations);

        service.OpenAsset(new OpenAssetRequest { Uri = uri });
        service.OpenAsset(new OpenAssetRequest { Uri = uri });

        Assert.Equal(1, enumerations);
    }

    private static WpfAssetService CreateService(Func<string, Stream?> opener)
        => new(
            typeof(WpfAssetService).Assembly,
            () => [typeof(WpfAssetServiceTests).Assembly],
            opener);

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);
}
