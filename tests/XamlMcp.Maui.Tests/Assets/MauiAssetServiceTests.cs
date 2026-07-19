using System.Text;
using XamlMcp.Maui.Assets;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Assets;

public sealed class MauiAssetServiceTests
{
    [Fact]
    public async Task Enumeration_And_Open_Should_Use_Sorted_Issued_Identifiers_Mime_And_Exact_Bytes()
    {
        var backend = Backend(
            ["images/icon.png", "docs/read me.txt"],
            ("images/icon.png", new byte[] { 1, 2, 3 }),
            ("docs/read me.txt", Encoding.UTF8.GetBytes("hello")));
        var service = new MauiAssetService(backend);

        var assets = await service.GetAssetsAsync(CancellationToken.None);
        var textId = Assert.Single(assets.Assets, id => id.Contains("read%20me.txt", StringComparison.Ordinal));
        var result = await service.OpenAssetAsync(
            new OpenAssetRequest { Uri = textId, MaxBytes = 10 },
            CancellationToken.None);

        Assert.Equal(assets.Assets.Order(StringComparer.Ordinal), assets.Assets);
        Assert.Equal("text/plain", result.ContentType);
        Assert.Equal(5, result.Length);
        Assert.Equal("hello", Encoding.UTF8.GetString(result.Data));
    }

    [Fact]
    public async Task Open_Should_Reject_Unissued_Traversal_And_Stale_Identifiers()
    {
        var backend = Backend(["old.txt"], ("old.txt", [1]));
        var service = new MauiAssetService(backend);
        var old = Assert.Single((await service.GetAssetsAsync(CancellationToken.None)).Assets);
        backend.SetManifest(["new.txt"]);
        backend.Set("new.txt", [2]);
        await service.GetAssetsAsync(CancellationToken.None);

        var stale = await Assert.ThrowsAsync<InspectorRpcException>(() => service.OpenAssetAsync(
            new OpenAssetRequest { Uri = old }, CancellationToken.None));
        var traversal = await Assert.ThrowsAsync<InspectorRpcException>(() => service.OpenAssetAsync(
            new OpenAssetRequest { Uri = "maui-asset:///../secret.txt" }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, stale.Code);
        Assert.Equal(InspectorErrorCode.InvalidQuery, traversal.Code);
    }

    [Fact]
    public async Task Open_Should_Reject_Missing_Truncated_And_Over_Cap_Files()
    {
        var backend = Backend(["missing.txt"]);
        var service = new MauiAssetService(backend);
        var id = Assert.Single((await service.GetAssetsAsync(CancellationToken.None)).Assets);
        var missing = await Assert.ThrowsAsync<InspectorRpcException>(() => service.OpenAssetAsync(
            new OpenAssetRequest { Uri = id }, CancellationToken.None));

        backend.Set("missing.txt", new byte[20]);
        var tooLarge = await Assert.ThrowsAsync<InspectorRpcException>(() => service.OpenAssetAsync(
            new OpenAssetRequest { Uri = id, MaxBytes = 10 }, CancellationToken.None));

        backend.SetStream("missing.txt", () => new LengthMismatchStream(new byte[] { 1, 2 }, 3));
        var truncated = await Assert.ThrowsAsync<InspectorRpcException>(() => service.OpenAssetAsync(
            new OpenAssetRequest { Uri = id, MaxBytes = 10 }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, missing.Code);
        Assert.Equal(InspectorErrorCode.TooLarge, tooLarge.Code);
        Assert.Equal(InspectorErrorCode.InvalidQuery, truncated.Code);
    }

    [Fact]
    public async Task Operations_Should_Observe_Cancellation()
    {
        var service = new MauiAssetService(Backend(["a.txt"], ("a.txt", [1])));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GetAssetsAsync(cancellation.Token));
    }

    private static StubBackend Backend(
        IReadOnlyList<string> assets,
        params (string Name, byte[] Data)[] files)
    {
        var backend = new StubBackend();
        backend.SetManifest(assets);
        foreach (var (name, data) in files)
        {
            backend.Set(name, data);
        }
        return backend;
    }

    private sealed class StubBackend : IMauiPackagedFileBackend
    {
        private readonly Dictionary<string, Func<Stream>> _files = new(StringComparer.Ordinal);

        public void SetManifest(IReadOnlyList<string> assets)
            => Set(MauiAssetManifest.ReservedLogicalName, MauiAssetManifest.Create(assets).ToJsonBytes());

        public void Set(string name, byte[] data) => SetStream(name, () => new MemoryStream(data));
        public void SetStream(string name, Func<Stream> stream) => _files[name] = stream;

        public ValueTask<Stream> OpenAsync(string logicalName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return _files.TryGetValue(logicalName, out var stream)
                ? ValueTask.FromResult(stream())
                : ValueTask.FromException<Stream>(new FileNotFoundException(logicalName));
        }
    }

    private sealed class LengthMismatchStream(byte[] data, long reportedLength) : MemoryStream(data)
    {
        public override long Length => reportedLength;
    }
}
