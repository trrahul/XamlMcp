using System.Text;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Assets;
using Xunit;

namespace XamlMcp.WinUI.Tests.Assets;

public sealed class WinUiAssetServiceTests
{
    [Fact]
    public void Assets_Should_Enumerate_Opaque_Rooted_Ids_And_RoundTrip_Exact_Bytes()
    {
        using var fixture = new AssetRoot();
        fixture.Write("text fixture.txt", "hello");
        fixture.Write("nested/image.svg", "<svg/>");
        var service = new WinUiAssetService(fixture.Path);

        var assets = service.GetAssets();

        Assert.Equal(assets.Assets.Order(StringComparer.Ordinal), assets.Assets);
        Assert.All(assets.Assets, uri => Assert.StartsWith("xamlmcp-asset:///", uri, StringComparison.Ordinal));
        var text = Assert.Single(assets.Assets, uri => uri.EndsWith("text%20fixture.txt", StringComparison.Ordinal));
        var opened = service.OpenAsset(new OpenAssetRequest { Uri = text, MaxBytes = 5 });
        Assert.Equal("text/plain", opened.ContentType);
        Assert.Equal(5, opened.Length);
        Assert.Equal("hello", Encoding.UTF8.GetString(opened.Data));

        AssertCode(InspectorErrorCode.TooLarge, () => service.OpenAsset(
            new OpenAssetRequest { Uri = text, MaxBytes = 4 }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = "xamlmcp-asset:///../secret.txt" }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = "xamlmcp-asset:///%2e%2e%2fsecret.txt" }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = "file:///secret.txt" }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = "xamlmcp-asset:///missing.txt" }));
        AssertCode(InspectorErrorCode.InvalidQuery, () => service.OpenAsset(
            new OpenAssetRequest { Uri = text, MaxBytes = 0 }));
    }

    [Fact]
    public void OpenAsset_Should_Require_A_Current_Issued_Id_And_Reject_Escaping_Symlinks()
    {
        using var fixture = new AssetRoot();
        fixture.Write("inside.txt", "inside");
        File.WriteAllText(fixture.OutsidePath, "outside");
        File.CreateSymbolicLink(System.IO.Path.Combine(fixture.Path, "escape.txt"), fixture.OutsidePath);
        var service = new WinUiAssetService(fixture.Path);
        const string id = "xamlmcp-asset:///inside.txt";

        AssertCode(InspectorErrorCode.InvalidQuery,
            () => service.OpenAsset(new OpenAssetRequest { Uri = id }));
        var assets = service.GetAssets();
        Assert.Contains(id, assets.Assets);
        Assert.DoesNotContain("xamlmcp-asset:///escape.txt", assets.Assets);
        File.Delete(System.IO.Path.Combine(fixture.Path, "inside.txt"));
        AssertCode(InspectorErrorCode.InvalidQuery,
            () => service.OpenAsset(new OpenAssetRequest { Uri = id }));
    }

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private sealed class AssetRoot : IDisposable
    {
        public AssetRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"xamlmcp-winui-assets-{Guid.NewGuid():N}");
            OutsidePath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"xamlmcp-winui-outside-{Guid.NewGuid():N}.txt");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }
        public string OutsidePath { get; }

        public void Write(string relativePath, string value)
        {
            var path = System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, value, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
            if (File.Exists(OutsidePath)) { File.Delete(OutsidePath); }
        }
    }
}
