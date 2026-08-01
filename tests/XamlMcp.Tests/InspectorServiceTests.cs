using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using XamlMcp.Avalonia;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Observation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using XamlMcp.Tests.Nodes;
using Xunit;

namespace XamlMcp.Tests;

public class InspectorServiceTests
{
    private static JsonRpcRequest Request(string method, object? @params = null)
        => new()
        {
            Method = method,
            Id = JsonSerializer.SerializeToElement(1),
            Params = @params is null
                ? null
                : JsonSerializer.SerializeToElement(@params, InspectorJson.Options),
        };

    private static InspectorService CreateService(IRootsProvider roots)
        => CreateService(roots, AvaloniaCompat.Create());

    private static InspectorService CreateService(IRootsProvider roots, AvaloniaCompat compat)
        => new(
            compat,
            new NodeRegistry(),
            roots,
            new TopLevelJournal(),
            new UiDispatcher());

    // No shim is unresolved on either supported Avalonia line today, so no capability is
    // naturally disabled; this forces compat-gated entries off via reflection
    // on the read-only Capabilities snapshot to exercise the disabled-routing path for real.
    private static AvaloniaCompat CreateCompatWithStylesDisabled()
    {
        var compat = AvaloniaCompat.Create();
        var backingField = typeof(AvaloniaCompat)
            .GetField("<Capabilities>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("AvaloniaCompat.Capabilities backing field not found.");
        backingField.SetValue(compat, compat.Capabilities with { StyleDiagnostics = false });
        return compat;
    }

    private static AvaloniaCompat CreateCompatWithBindingsDisabled()
    {
        var compat = AvaloniaCompat.Create();
        var backingField = typeof(AvaloniaCompat)
            .GetField("<Capabilities>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("AvaloniaCompat.Capabilities backing field not found.");
        backingField.SetValue(compat, compat.Capabilities with { BindingDiagnostics = false });
        return compat;
    }

    [Fact]
    public async Task Every_Routed_Method_Should_Have_A_Capability_Entry()
    {
        // The routing registry now carries each method's capability key (scan F5), so routing
        // and advertisement cannot drift; this pins the wire-name -> capability-key naming
        // itself. Known limit: the map is hand-maintained - a new method skipped here is not
        // name-checked (its registry entry still guarantees routing + a capability entry).
        var methodCapabilities = new Dictionary<string, string>
        {
            ["getTree"] = "tree",
            ["search"] = "search",
            ["getAncestors"] = "ancestors",
            ["getProps"] = "props",
            ["setProp"] = "set-prop",
            ["getStyles"] = "styles",
            ["getBindings"] = "bindings",
            ["getResources"] = "resources",
            ["screenshot"] = "screenshot",
            ["pseudoClass"] = "pseudo-class",
            ["input"] = "input",
            ["invokeAction"] = "action",
            ["getAssets"] = "assets",
            ["openAsset"] = "open-asset",
        };

        var notFound = await HeadlessFixture.Dispatch(async () =>
        {
            var service = CreateService(new ListRootsProvider());
            var tools = service.BuildCapabilities().Tools;
            var missing = new List<string>();

            foreach (var (method, capability) in methodCapabilities)
            {
                if (!tools.ContainsKey(capability))
                {
                    missing.Add($"{method}: no capability '{capability}'");
                }

                try
                {
                    await service.HandleAsync(Request(method, new { }), CancellationToken.None);
                }
                catch (InspectorRpcException ex) when (ex.Code == InspectorErrorCode.MethodNotFound)
                {
                    missing.Add($"{method}: not routed");
                }
                catch (Exception)
                {
                    // Any other outcome (bad params, empty roots, shim gaps) proves routing.
                }
            }

            return missing;
        });

        Assert.Empty(notFound);
    }

    [Fact]
    public async Task BuildCapabilities_Should_Report_The_Exact_Tool_Dictionary()
    {
        // Full wire-contract pin: a registry regression dropping, adding, or re-gating a
        // capability entry must fail here, not surface as a silently changed advertisement.
        var avaloniaCapabilities = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()).BuildCapabilities());
        var tools = avaloniaCapabilities.Tools;

        var expected = new Dictionary<string, bool>
        {
            ["tree"] = true,
            ["search"] = true,
            ["search.styleClass"] = true,
            ["search.pseudoClass"] = true,
            ["ancestors"] = true,
            ["props"] = true,
            ["set-prop"] = true,
            ["styles"] = tools["styles"],
            ["bindings"] = tools["bindings"],
            ["input"] = true,
            ["input-raw"] = tools["input-raw"],
            ["input-routed"] = true,
            ["action"] = true,
            ["action.command"] = true,
            ["assets"] = true,
            ["open-asset"] = true,
            ["resources"] = true,
            ["screenshot"] = true,
            ["pseudo-class"] = true,
            ["observe"] = true,
        };

        // styles/bindings/input-raw are shim-gated (environment-dependent); assert presence via the
        // self-reference above and everything else exactly, with no extra keys.
        Assert.Equal(expected.Count, tools.Count);
        foreach (var (key, value) in expected)
        {
            Assert.True(tools.TryGetValue(key, out var actual), $"missing capability '{key}'");
            Assert.Equal(value, actual);
        }
        Assert.True(avaloniaCapabilities.Tools["input-routed"]);
    }

    [Fact]
    public async Task Asset_Methods_Should_Route_Through_The_Serialized_Ui_Dispatcher()
    {
        // Regression pin: AssetLoader's assembly-name cache is an
        // unsynchronized Dictionary shared with the app's UI thread, so these two methods MUST
        // dispatch through the UiDispatcher. The test body runs ON the UI thread, so a
        // dispatcher-routed call cannot have completed synchronously - while a reverted
        // Task.FromResult fast path completes instantly and fails the IsCompleted asserts.
        var (getAssetsEarly, openAssetEarly) = await HeadlessFixture.Dispatch(async () =>
        {
            var service = CreateService(new ListRootsProvider());

            var getAssetsTask = service.HandleAsync(Request("getAssets"), CancellationToken.None);
            var getAssetsCompletedSynchronously = getAssetsTask.IsCompleted;
            await getAssetsTask;

            var openAssetTask = service.HandleAsync(
                Request("openAsset", new { uri = "avares://XamlMcp.Tests/Assets/fixture.txt" }),
                CancellationToken.None);
            var openAssetCompletedSynchronously = openAssetTask.IsCompleted;
            await openAssetTask;

            return (getAssetsCompletedSynchronously, openAssetCompletedSynchronously);
        });

        Assert.False(getAssetsEarly);
        Assert.False(openAssetEarly);
    }

    [Fact]
    public async Task GetTree_Should_Round_Trip_A_TreeResult()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button { Name = "ok" } };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });

        var result = await HeadlessFixture.Dispatch(
            async () => await service.HandleAsync(Request("getTree", new { }), CancellationToken.None));

        var tree = Assert.IsType<TreeResult>(result);
        Assert.True(tree.SnapshotId >= 1);
        Assert.Single(tree.Roots);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task SetProp_Should_Round_Trip_Through_The_Wire_Method()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button { Name = "ok" } };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });

        var result = await HeadlessFixture.Dispatch(async () =>
        {
            var tree = Assert.IsType<TreeResult>(
                await service.HandleAsync(Request("getTree", new { }), CancellationToken.None));
            var root = tree.Roots[0];

            var setPropRequest = new SetPropRequest
            {
                Target = new TargetDto { SnapshotId = tree.SnapshotId, NodeId = root.NodeId },
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "200", "Double", null, false),
            };

            return await service.HandleAsync(Request("setProp", setPropRequest), CancellationToken.None);
        });

        var setPropResult = Assert.IsType<SetPropResult>(result);
        Assert.Equal("200", setPropResult.EffectiveValue.Text);
        Assert.Equal("LocalValue", setPropResult.NewPriority);

        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task An_Unknown_Method_Should_Error_Method_Not_Found()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(
            () => service.HandleAsync(Request("teleport"), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.MethodNotFound, ex.Code);
        Assert.Contains("teleport", ex.Message);
    }

    [Fact]
    public async Task GetCapabilities_Should_Report_Implemented_Tools_And_Shim_Flags()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));

        var result = await service.HandleAsync(Request("getCapabilities"), CancellationToken.None);

        var capabilities = Assert.IsType<CapabilitiesDto>(result);
        Assert.Equal("XamlMcp.Avalonia", capabilities.Product);
        Assert.Equal(ProtocolInfo.ProtocolVersion, capabilities.ProtocolVersion);
        Assert.Equal("avalonia", capabilities.FrameworkId);
        Assert.True(capabilities.Tools["search.styleClass"]);
        Assert.True(capabilities.Tools["search.pseudoClass"]);
        Assert.True(capabilities.Tools["tree"]);
        Assert.True(capabilities.Tools["search"]);
        Assert.True(capabilities.Tools["ancestors"]);
        Assert.True(capabilities.Tools["props"]);
        Assert.True(capabilities.Tools["set-prop"]);
        Assert.True(capabilities.Tools.ContainsKey("styles"));
        Assert.True(capabilities.Tools.ContainsKey("bindings"));
        Assert.True(capabilities.Tools.ContainsKey("input-raw"));
        Assert.True(capabilities.Tools["resources"]);
        Assert.True(capabilities.Tools["screenshot"]);
        Assert.True(capabilities.Tools["pseudo-class"]);
        Assert.NotEmpty(capabilities.FrameworkVersion);
    }

    [Fact]
    public async Task Malformed_Params_Should_Error_Invalid_Query()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));

        var code = await HeadlessFixture.Dispatch(async () =>
        {
            try
            {
                // TreeRequest is a JSON object on the wire; an array can never deserialize into
                // it, so this exercises the JsonException-to-InvalidQuery translation.
                await service.HandleAsync(Request("getTree", new[] { 1, 2, 3 }), CancellationToken.None);
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, code);
    }

    [Fact]
    public async Task Calling_A_Disabled_Capability_Should_Return_Unsupported_Capability()
    {
        var code = await HeadlessFixture.Dispatch(async () =>
        {
            var service = CreateService(new ListRootsProvider(), CreateCompatWithStylesDisabled());
            try
            {
                await service.HandleAsync(Request("getStyles"), CancellationToken.None);
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, code);
    }

    [Fact]
    public async Task GetBindings_Should_Round_Trip_Through_The_Wire_Method()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var text = new TextBlock { Name = "bound", DataContext = new { Name = "Ada" } };
            text.Bind(TextBlock.TextProperty, new global::Avalonia.Data.Binding("Name"));
            var window = new Window { Content = text };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });

        var result = await HeadlessFixture.Dispatch(async () =>
        {
            var tree = Assert.IsType<TreeResult>(await service.HandleAsync(
                Request("getTree", new { scope = "logical" }), CancellationToken.None));
            Assert.NotNull(tree.Roots[0].Children);
            var target = Assert.Single(tree.Roots[0].Children!, child => child.Name == "bound");
            return await service.HandleAsync(Request(
                ProtocolMethods.GetBindings,
                new TargetRequest
                {
                    Target = new TargetDto { SnapshotId = tree.SnapshotId, NodeId = target.NodeId },
                }), CancellationToken.None);
        });

        var bindings = Assert.IsType<BindingsResult>(result);
        Assert.Equal("active", Assert.Single(bindings.Bindings).Status);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task GetBindings_When_Compat_Is_Disabled_Should_Return_Unsupported_Capability()
    {
        var code = await HeadlessFixture.Dispatch(async () =>
        {
            var service = CreateService(new ListRootsProvider(), CreateCompatWithBindingsDisabled());
            try
            {
                await service.HandleAsync(Request(ProtocolMethods.GetBindings), CancellationToken.None);
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, code);
    }

    [Fact]
    public async Task GetAncestors_With_A_Stale_Ref_Should_Surface_Stale_Snapshot()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));

        // Advance the registry to snapshot 1 via getTree, then present a snapshot-0 ref.
        // Dispatched through the session so the headless UI thread pumps the operations.
        var code = await HeadlessFixture.Dispatch(async () =>
        {
            await service.HandleAsync(Request("getTree", new { }), CancellationToken.None);
            try
            {
                await service.HandleAsync(
                    Request("getAncestors", new TargetRequest
                    {
                        Target = new TargetDto { SnapshotId = 0, NodeId = 0 },
                    }), CancellationToken.None);
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.StaleSnapshot, code);
    }
}
