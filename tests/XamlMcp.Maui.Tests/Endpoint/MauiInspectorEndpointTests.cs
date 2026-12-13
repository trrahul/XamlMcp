using System.Text.Json;
using System.Windows.Input;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using XamlMcp.Maui.Assets;
using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Observation;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Endpoint;

public sealed class MauiInspectorEndpointTests
{
    [Fact]
    public void Building_Capabilities_Should_Advertise_Only_The_Logical_Slice()
    {
        var endpoint = CreateEndpoint(new Button());

        var capabilities = endpoint.BuildCapabilities();

        Assert.Equal("XamlMcp.Maui", capabilities.Product);
        Assert.Equal("maui", capabilities.FrameworkId);
        Assert.Equal(ProtocolInfo.ProtocolVersion, capabilities.ProtocolVersion);
        Assert.Equal(
            ["action", "action.command", "ancestors", "assets", "bindings", "failures", "hit-test", "input", "input-raw", "input-routed", "observe",
             "open-asset", "props", "props.complete", "props.sourceLocation", "pseudo-class", "pseudo-classes", "resources", "screenshot", "screenshot.nodeMap",
             "search", "search.pseudoClass", "search.styleClass", "set-prop", "styles", "tree", "wait-for"],
            capabilities.Tools.Keys.OrderBy(key => key, StringComparer.Ordinal));
        Assert.All(
            ["tree", "search", "search.styleClass", "ancestors", "props", "set-prop", "styles", "resources", "hit-test", "action", "action.command", "observe"],
            key => Assert.True(capabilities.Tools[key]));
        Assert.All(
            capabilities.Tools.Where(item => item.Key is not "tree" and not "search"
                and not "ancestors" and not "props" and not "set-prop" and not "resources" and not "hit-test"
                and not "action" and not "action.command" and not "search.styleClass" and not "styles"
                and not "observe" and not "props.sourceLocation"),
            item => Assert.False(item.Value));
        Assert.Equal(
            MauiSourceLocationProvider.DiagnosticsEnabled(),
            capabilities.Tools["props.sourceLocation"]);
        Assert.False(capabilities.Tools["failures"]);
    }

    [Fact]
    public async Task Calling_GetCapabilities_Should_Return_The_Same_Table()
    {
        var endpoint = CreateEndpoint(new Button());

        var result = Assert.IsType<CapabilitiesDto>(await endpoint.HandleAsync(
            new JsonRpcRequest { Method = "getCapabilities" },
            CancellationToken.None));

        Assert.Equal(
            JsonSerializer.Serialize(endpoint.BuildCapabilities(), InspectorJson.Options),
            JsonSerializer.Serialize(result, InspectorJson.Options));
    }

    [Fact]
    public async Task Calling_Enabled_Routes_Should_Inspect_Mutate_Resource_And_Command()
    {
        var command = new RecordingCommand();
        var button = new Button
        {
            AutomationId = "run",
            Text = "Run",
            Command = command,
            CommandParameter = "from-button",
        };
        button.Resources["accent"] = "blue";
        var endpoint = CreateEndpoint(button);

        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest { Scope = "logical" }),
            CancellationToken.None));
        Assert.Single(tree.Roots);
        var search = Assert.IsType<SearchResult>(await endpoint.HandleAsync(
            Request("search", new SearchRequest { Name = "run" }),
            CancellationToken.None));
        var reference = new NodeRef(search.SnapshotId, Assert.Single(search.Matches).NodeId);
        var locator = new TargetDto { AutomationId = "run" };
        var props = Assert.IsType<PropsResult>(await endpoint.HandleAsync(
            Request("getProps", new PropsRequest { Target = locator, Filter = "Text" }),
            CancellationToken.None));
        Assert.Contains(props.Properties, row => row.Name == nameof(Button.Text));
        Assert.Contains("command", props.Patterns);

        var set = Assert.IsType<SetPropResult>(await endpoint.HandleAsync(
            Request("setProp", new SetPropRequest
            {
                Target = locator,
                Name = nameof(Button.Text),
                Value = new ValueDto(ValueKind.String, "Changed", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            }),
            CancellationToken.None));
        Assert.Equal("Changed", set.EffectiveValue.Text);

        var resources = Assert.IsType<ResourcesResult>(await endpoint.HandleAsync(
            Request("getResources", new ResourcesRequest { Target = Target(reference) }),
            CancellationToken.None));
        Assert.Contains(resources.Resources, row => row.Key == "accent");

        Assert.IsType<ActionResult>(await endpoint.HandleAsync(
            Request("invokeAction", new ActionRequest
            {
                Target = Target(reference),
                Pattern = "command",
                Observe = new ObserveOptionsDto { Enabled = false },
            }),
            CancellationToken.None));
        Assert.Equal("from-button", command.LastParameter);

        var styles = Assert.IsType<StylesResult>(await endpoint.HandleAsync(
            Request("getStyles", new TargetRequest { Target = Target(reference) }),
            CancellationToken.None));
        Assert.True(styles.Degraded);
        var nextTree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest { Scope = "logical" }), CancellationToken.None));
        Assert.Equal(search.SnapshotId + 1, nextTree.SnapshotId);
    }

    [Theory]
    [InlineData("screenshot")]
    [InlineData("pseudoClass")]
    [InlineData("getPseudoClasses")]
    [InlineData("input")]
    [InlineData("getAssets")]
    [InlineData("openAsset")]
    [InlineData("getBindings")]
    [InlineData("waitFor")]
    public async Task Calling_A_Disabled_Method_Should_Return_Unsupported_Capability(string method)
    {
        var endpoint = CreateEndpoint(new Button());

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(
            () => endpoint.HandleAsync(new JsonRpcRequest { Method = method }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
    }

    [Fact]
    public async Task Platform_Screenshot_Should_Reject_Node_Map_As_A_Typed_Gap()
    {
        var backend = new PlatformBackend();
        var platform = MauiUnavailablePlatform.Services with
        {
            ViewResolver = backend,
            Screenshot = backend,
        };
        var endpoint = new MauiInspectorEndpoint(MauiInspectorComposition.Create(
            new MauiDispatcher(new InlineDispatcher()),
            new StaticRoots(new Button()),
            applicationResources: static () => null,
            platform));

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            Request("screenshot", new ScreenshotRequest { IncludeNodeMap = true }),
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
        Assert.False(endpoint.BuildCapabilities().Tools["wait-for"]);
        Assert.False(endpoint.BuildCapabilities().Tools["screenshot.nodeMap"]);
        Assert.True(endpoint.BuildCapabilities().Tools["hit-test"]);
    }

    [Fact]
    public async Task Calling_An_Unknown_Method_Should_Return_Method_Not_Found()
    {
        var endpoint = CreateEndpoint(new Button());

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(
            () => endpoint.HandleAsync(
                new JsonRpcRequest { Method = "missing" },
                CancellationToken.None));

        Assert.Equal(InspectorErrorCode.MethodNotFound, exception.Code);
    }

    [Fact]
    public async Task Asset_Routes_Should_Enable_Only_When_A_Packaged_File_Backend_Is_Composed()
    {
        var backend = new AssetBackend();
        var platform = MauiUnavailablePlatform.Services with
        {
            PackagedFiles = backend,
        };
        var composition = MauiInspectorComposition.Create(
            new MauiDispatcher(new InlineDispatcher()),
            new StaticRoots(new Button()),
            applicationResources: static () => null,
            platform);
        var endpoint = new MauiInspectorEndpoint(composition);

        var capabilities = endpoint.BuildCapabilities();
        var assets = Assert.IsType<AssetsResult>(await endpoint.HandleAsync(
            new JsonRpcRequest { Method = "getAssets" }, CancellationToken.None));
        var result = Assert.IsType<OpenAssetResult>(await endpoint.HandleAsync(
            Request("openAsset", new OpenAssetRequest { Uri = Assert.Single(assets.Assets) }),
            CancellationToken.None));

        Assert.True(capabilities.Tools["assets"]);
        Assert.True(capabilities.Tools["open-asset"]);
        Assert.Equal("fixture", System.Text.Encoding.UTF8.GetString(result.Data));
    }

    [Fact]
    public async Task Platform_Routes_Should_Enable_And_Delegate_Only_When_Backends_Are_Composed()
    {
        var root = new Button { AutomationId = "platform-target" };
        var backend = new PlatformBackend();
        var platform = MauiUnavailablePlatform.Services with
        {
            ViewResolver = backend,
            Screenshot = backend,
            Input = backend,
            Action = backend,
        };
        var endpoint = new MauiInspectorEndpoint(MauiInspectorComposition.Create(
            new MauiDispatcher(new InlineDispatcher()),
            new StaticRoots(root),
            applicationResources: static () => null,
            platform));
        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest { Scope = "logical" }), default));
        var reference = new NodeRef(tree.SnapshotId, Assert.Single(tree.Roots).NodeId);

        var mauiCapabilities = endpoint.BuildCapabilities();
        var screenshot = Assert.IsType<ScreenshotResult>(await endpoint.HandleAsync(
            Request("screenshot", new ScreenshotRequest { Target = Target(reference) }), default));
        var input = Assert.IsType<InputResult>(await endpoint.HandleAsync(
            Request("input", new InputRequest
            {
                Target = Target(reference),
                Kind = "click",
                Mechanism = "raw",
                Observe = new ObserveOptionsDto { Enabled = false },
            }), default));
        var action = Assert.IsType<ActionResult>(await endpoint.HandleAsync(
            Request("invokeAction", new ActionRequest
            {
                Target = Target(reference),
                Pattern = "toggle",
                Observe = new ObserveOptionsDto { Enabled = false },
            }), default));

        Assert.True(mauiCapabilities.Tools["screenshot"]);
        Assert.True(mauiCapabilities.Tools["input"]);
        Assert.True(mauiCapabilities.Tools["input-raw"]);
        Assert.Equal(
            string.Equals(platform.Input.Mechanism, "routed", StringComparison.Ordinal),
            mauiCapabilities.Tools["input-routed"]);
        Assert.Equal("png", screenshot.Format);
        Assert.Equal("raw", input.Mechanism);
        Assert.Equal("toggle", action.Pattern);
        Assert.Equal(3, backend.ResolveCalls);
        Assert.Equal(1, backend.ActionCalls);
    }

    [Fact]
    public async Task Calling_With_Malformed_Params_Should_Return_Invalid_Query()
    {
        var endpoint = CreateEndpoint(new Button());
        using var document = JsonDocument.Parse("42");

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(
            () => endpoint.HandleAsync(
                new JsonRpcRequest { Method = "getTree", Params = document.RootElement.Clone() },
                CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Theory]
    [InlineData("setProp")]
    [InlineData("invokeAction")]
    public async Task Calling_A_Mutator_Without_Observation_Options_Should_Return_A_Digest(
        string method)
    {
        var endpoint = CreateEndpoint(new Button { Command = new RecordingCommand() });
        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest { Scope = "logical" }),
            CancellationToken.None));
        var reference = new NodeRef(tree.SnapshotId, Assert.Single(tree.Roots).NodeId);

        var result = await endpoint.HandleAsync(
            Request(method, method == "setProp"
                ? (object)new SetPropRequest
                {
                    Target = Target(reference),
                    Name = nameof(Button.Text),
                    Value = new ValueDto(ValueKind.String, "changed", null, null, false),
                }
                : new ActionRequest { Target = Target(reference), Pattern = "command" }),
            CancellationToken.None);

        Assert.NotNull(method == "setProp"
            ? Assert.IsType<SetPropResult>(result).Digest
            : Assert.IsType<ActionResult>(result).Digest);
    }

    [Theory]
    [InlineData("setProp")]
    [InlineData("input")]
    [InlineData("invokeAction")]
    public async Task Calling_An_Observed_Mutator_Should_Budget_The_Settle_Period(
        string method)
    {
        var root = new Button { Command = new RecordingCommand() };
        var dispatcher = new RecordingDispatcher();
        var backend = new PlatformBackend();
        var platform = MauiUnavailablePlatform.Services with
        {
            ViewResolver = backend,
            Input = backend,
            Action = backend,
        };
        var endpoint = new MauiInspectorEndpoint(MauiInspectorComposition.Create(
            dispatcher,
            new StaticRoots(root),
            applicationResources: static () => null,
            platform));
        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest { Scope = "logical" }), default));
        var reference = new NodeRef(tree.SnapshotId, Assert.Single(tree.Roots).NodeId);
        var observe = new ObserveOptionsDto { SettleMs = ProtocolObserveRules.MaxSettleMs };
        object parameters = method switch
        {
            "setProp" => new SetPropRequest
            {
                Target = Target(reference),
                Name = nameof(Button.Text),
                Value = new ValueDto(ValueKind.String, "changed", null, null, false),
                Observe = observe,
            },
            "input" => new InputRequest
            {
                Target = Target(reference),
                Kind = "click",
                Mechanism = "raw",
                Observe = observe,
            },
            _ => new ActionRequest { Target = Target(reference), Pattern = "command", Observe = observe },
        };
        dispatcher.CaptureOnly = true;

        await Assert.ThrowsAsync<TimeoutCapturedException>(() => endpoint.HandleAsync(
            Request(method, parameters), default));

        Assert.Equal(
            MauiDispatcher.DefaultTimeout +
                TimeSpan.FromMilliseconds(ProtocolObserveRules.MaxSettleMs),
            dispatcher.LastTimeout);
    }

    private static MauiInspectorEndpoint CreateEndpoint(IVisualTreeElement root)
        => new(
            new MauiDispatcher(new InlineDispatcher()),
            new StaticRoots(root),
            applicationResources: static () => null);

    private static JsonRpcRequest Request<T>(string method, T value)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(value, InspectorJson.Options),
        };

    private static TargetDto Target(NodeRef reference)
        => new() { SnapshotId = reference.SnapshotId, NodeId = reference.NodeId };

    private sealed class StaticRoots(params IVisualTreeElement[] roots) : IMauiRootsProvider
    {
        public IReadOnlyList<IVisualTreeElement> GetRoots() => roots;
    }

    private sealed class InlineDispatcher : IDispatcher
    {
        public bool IsDispatchRequired => false;
        public bool Dispatch(Action action) { action(); return true; }
        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
        public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
    }

    private sealed class RecordingDispatcher : IMauiPlatformDispatcher
    {
        public bool CaptureOnly { get; set; }
        public TimeSpan? LastTimeout { get; private set; }

        public async Task<T> RunAsync<T>(
            Func<CancellationToken, Task<T>> callback,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            LastTimeout = timeout;
            if (CaptureOnly)
            {
                throw new TimeoutCapturedException();
            }
            return await callback(cancellationToken);
        }
    }

    private sealed class TimeoutCapturedException : Exception;

    private sealed class RecordingCommand : ICommand
    {
        public object? LastParameter { get; private set; }
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => LastParameter = parameter;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class AssetBackend : IMauiPackagedFileBackend
    {
        public ValueTask<Stream> OpenAsync(string logicalName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = logicalName == MauiAssetManifest.ReservedLogicalName
                ? MauiAssetManifest.Create(["fixture.txt"]).ToJsonBytes()
                : System.Text.Encoding.UTF8.GetBytes("fixture");
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes));
        }
    }

    private sealed class PlatformBackend :
        IMauiPlatformViewResolver,
        IMauiScreenshotBackend,
        IMauiInputBackend,
        IMauiActionBackend
    {
        public int ResolveCalls { get; private set; }
        public int ActionCalls { get; private set; }
        public bool SupportsRaw => true;
        public string Mechanism => "raw";

        public ValueTask<MauiPlatformViewLease> ResolveAsync(
            IVisualTreeElement element,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ResolveCalls++;
            return ValueTask.FromResult(new MauiPlatformViewLease(
                element, new object(), new object(), static () => true));
        }

        public Task<ScreenshotResult> CaptureAsync(
            MauiPlatformViewLease? target,
            ScreenshotRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            target?.EnsureCurrent();
            return Task.FromResult(new ScreenshotResult("png", 1, 1, 1, [1]));
        }

        public Task<InputResult> SendAsync(
            MauiPlatformViewLease? target,
            InputRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            target?.EnsureCurrent();
            return Task.FromResult(new InputResult("raw", request.Kind, "Button", "platform-target"));
        }

        public IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target) => ["toggle"];

        public Task<ActionResult> InvokeAsync(
            MauiPlatformViewLease target,
            ActionRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            target.EnsureCurrent();
            ActionCalls++;
            return Task.FromResult(new ActionResult(request.Pattern, null));
        }
    }
}
