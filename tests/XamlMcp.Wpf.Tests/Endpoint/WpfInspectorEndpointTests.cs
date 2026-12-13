using System.Diagnostics;
using System.Runtime.Versioning;
using System.Reflection;
using System.Text.Json;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Data;
using System.Windows.Threading;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf;
using XamlMcp.Wpf.Assets;
using XamlMcp.Wpf.Dispatch;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Endpoint;

public sealed class WpfInspectorEndpointTests
{
    [Fact]
    public async Task Failure_Monitor_Should_Start_On_First_Failures_Query()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));
        var source = PresentationTraceSources.DataBindingSource;
        var initialListeners = source.Listeners.Count;
        var scope = endpoint.BeginAttachment();

        try
        {
            Assert.Equal(initialListeners, source.Listeners.Count);

            await endpoint.HandleAsync(
                Request(ProtocolMethods.GetFailures, new FailuresRequest()),
                CancellationToken.None);

            Assert.Equal(initialListeners + 1, source.Listeners.Count);
        }
        finally
        {
            scope.Dispose();
        }

        Assert.Equal(initialListeners, source.Listeners.Count);
    }

    [Fact]
    public async Task Invoke_With_Zero_Settle_Should_Complete_Provider_Queued_Click_Before_Returning()
    {
        await using var fixture = new WpfStaFixture();
        HwndSource? source = null;
        var clicked = false;
        try
        {
            var button = await fixture.InvokeAsync(() =>
            {
                var control = new Button { Name = "incrementButton", Content = "Increment" };
                control.Click += (_, _) => clicked = true;
                source = new HwndSource(new HwndSourceParameters("invoke-order")
                {
                    Width = 100,
                    Height = 40,
                    WindowStyle = 0,
                }) { RootVisual = control };
                return control;
            });
            var endpoint = new WpfInspectorEndpoint(
                new WpfDispatcher(fixture.Dispatcher), new StaticRoots(button));

            await endpoint.HandleAsync(Request(ProtocolMethods.InvokeAction, new ActionRequest
            {
                Target = new TargetDto { Name = "incrementButton" },
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { SettleMs = 0 },
            }), default);

            Assert.True(clicked);
        }
        finally
        {
            await fixture.InvokeAsync(() => { source?.Dispose(); return 0; });
        }
    }

    [Fact]
    public async Task Screenshot_With_Locator_NodeMap_Should_Own_Exactly_One_Fresh_Snapshot()
    {
        await using var fixture = new WpfStaFixture();
        HwndSource? source = null;
        try
        {
            var root = await fixture.InvokeAsync(() =>
            {
                source = new HwndSource(new HwndSourceParameters("mapped-screenshot")
                {
                    Width = 40,
                    Height = 30,
                    WindowStyle = 0,
                })
                {
                    RootVisual = new Border { Name = "CaptureRoot", Width = 40, Height = 30 },
                };
                return (Border)source.RootVisual;
            });
            var endpoint = new WpfInspectorEndpoint(
                new WpfDispatcher(fixture.Dispatcher), new StaticRoots(root));

            var result = Assert.IsType<ScreenshotResult>(await endpoint.HandleAsync(
                Request(ProtocolMethods.Screenshot, new ScreenshotRequest
                {
                    Target = new TargetDto { Name = "CaptureRoot" },
                    IncludeNodeMap = true,
                }), CancellationToken.None));

            Assert.True(result.SnapshotId > 0);
            Assert.All(result.NodeMap!, entry => Assert.Equal(result.SnapshotId, entry.Reference.SnapshotId));
        }
        finally
        {
            await fixture.InvokeAsync(() => { source?.Dispose(); return 0; });
        }
    }

    [Fact]
    public async Task Interaction_Slice_Capabilities_Should_Enable_Input_And_Action_Routes()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var capabilities = endpoint.BuildCapabilities();

        Assert.Equal("XamlMcp.Wpf", capabilities.Product);
        Assert.Equal("wpf", capabilities.FrameworkId);
        Assert.NotEmpty(capabilities.FrameworkVersion);
        Assert.Equal(2, capabilities.ProtocolVersion);
        Assert.Equal(ProtocolInfo.ProtocolVersion, capabilities.ProtocolVersion);
        Assert.Equal(
            ["action", "action.command", "ancestors", "assets", "bindings", "failures", "hit-test", "input", "input-raw", "input-routed", "observe",
             "open-asset", "props", "props.sourceLocation", "pseudo-class", "pseudo-classes", "resources", "screenshot", "screenshot.nodeMap", "search",
             "search.pseudoClass", "search.styleClass", "set-prop", "styles", "tree", "wait-for"],
            capabilities.Tools.Keys.OrderBy(key => key, StringComparer.Ordinal));
        Assert.True(capabilities.Tools["tree"]);
        Assert.True(capabilities.Tools["search"]);
        Assert.True(capabilities.Tools["ancestors"]);
        Assert.True(capabilities.Tools["props"]);
        Assert.False(capabilities.Tools["props.sourceLocation"]);
        Assert.True(capabilities.Tools["set-prop"]);
        Assert.True(capabilities.Tools["styles"]);
        Assert.True(capabilities.Tools["bindings"]);
        Assert.True(capabilities.Tools["resources"]);
        Assert.True(capabilities.Tools["screenshot"]);
        Assert.True(capabilities.Tools["screenshot.nodeMap"]);
        Assert.True(capabilities.Tools["hit-test"]);
        Assert.True(capabilities.Tools["assets"]);
        Assert.True(capabilities.Tools["open-asset"]);
        Assert.True(capabilities.Tools["input"]);
        Assert.True(capabilities.Tools["input-routed"]);
        Assert.True(capabilities.Tools["action"]);
        Assert.True(capabilities.Tools["action.command"]);
        Assert.True(capabilities.Tools["observe"]);
        Assert.True(capabilities.Tools["wait-for"]);
        Assert.All(
            capabilities.Tools.Where(capability =>
                capability.Key is not "tree" and not "search" and not "ancestors"
                    and not "props" and not "set-prop" and not "styles" and not "bindings" and not "failures" and not "resources"
                    and not "screenshot" and not "screenshot.nodeMap" and not "hit-test" and not "assets" and not "open-asset"
                    and not "input" and not "input-routed" and not "action" and not "action.command" and not "observe"
                    and not "wait-for"),
            capability => Assert.False(capability.Value));
    }

    [Fact]
    public async Task Failures_Should_Correlate_A_Binding_Trace_To_The_Preceding_Mutation_Cursor()
    {
        await using var fixture = new WpfStaFixture();
        var root = await fixture.InvokeAsync(() => new Button { Name = "target", Width = 20 });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher),
            new StaticRoots(root));
        using var attachment = ((IAttachmentScopedEndpoint)endpoint).BeginAttachment();

        await endpoint.HandleAsync(
            Request(ProtocolMethods.GetTree, new TreeRequest()),
            CancellationToken.None);

        var set = Assert.IsType<SetPropResult>(await endpoint.HandleAsync(
            Request(ProtocolMethods.SetProp, new SetPropRequest
            {
                Target = new TargetDto { Name = "target" },
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "30", null, null, false),
            }),
            CancellationToken.None));
        Assert.NotNull(set.FailureCursor);

        PresentationTraceSources.DataBindingSource.TraceEvent(
            TraceEventType.Warning,
            0,
            "Cannot find property 'Missing'.");
        PresentationTraceSources.DataBindingSource.Flush();

        var failures = Assert.IsType<FailuresResult>(await endpoint.HandleAsync(
            Request(ProtocolMethods.GetFailures, new FailuresRequest { Cursor = set.FailureCursor }),
            CancellationToken.None));
        Assert.Equal("path-error", Assert.Single(failures.Entries).Category);
    }

    [Fact]
    public async Task WaitFor_Exists_Should_Observe_A_Dispatcher_Scheduled_Node_After_The_First_Poll()
    {
        await using var fixture = new WpfStaFixture();
        var (panel, roots) = await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel();
            var roots = new SchedulingRoots(panel)
            {
                OnFirstRead = () => fixture.Dispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    () => panel.Children.Add(new Button { Name = "late" }))
            };
            return (panel, roots);
        });
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher), roots);

        var result = Assert.IsType<WaitForResult>(await endpoint.HandleAsync(
            Request("waitFor", Wait("late", WaitCondition.Exists)), CancellationToken.None));

        Assert.True(result.Satisfied);
        Assert.True(result.Observed.Exists);
        Assert.NotNull(result.Reference);
        Assert.True(roots.CallCount >= 2);
        GC.KeepAlive(panel);
    }

    [Fact]
    public async Task WaitFor_Visible_Should_Observe_A_Dispatcher_Scheduled_Visibility_Change_After_The_First_Poll()
    {
        await using var fixture = new WpfStaFixture();
        HwndSource? source = null;
        try
        {
            var (button, roots) = await fixture.InvokeAsync(() =>
            {
                var button = new Button { Name = "target", Visibility = Visibility.Hidden };
                source = new HwndSource(new HwndSourceParameters("endpoint-wait-visible")
                {
                    Width = 20,
                    Height = 20,
                    WindowStyle = 0,
                }) { RootVisual = button };
                var roots = new SchedulingRoots(button)
                {
                    OnFirstRead = () => fixture.Dispatcher.BeginInvoke(
                        DispatcherPriority.Background,
                        () => button.Visibility = Visibility.Visible)
                };
                return (button, roots);
            });
            var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher), roots);

            var result = Assert.IsType<WaitForResult>(await endpoint.HandleAsync(
                Request("waitFor", Wait("target", WaitCondition.Visible)), CancellationToken.None));

            Assert.True(result.Observed.Visible);
            Assert.True(roots.CallCount >= 2);
            GC.KeepAlive(button);
        }
        finally
        {
            await fixture.InvokeAsync(() => { source?.Dispose(); return 0; });
        }
    }

    [Fact]
    public async Task WaitFor_Property_Should_Observe_A_Dispatcher_Scheduled_Value_After_The_First_Poll()
    {
        await using var fixture = new WpfStaFixture();
        var (button, roots) = await fixture.InvokeAsync(() =>
        {
            var button = new Button { Name = "target", Width = 20 };
            var roots = new SchedulingRoots(button)
            {
                OnFirstRead = () => fixture.Dispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    () => button.Width = 40)
            };
            return (button, roots);
        });
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher), roots);
        var request = Wait("target", WaitCondition.Property) with
        {
            Property = new WaitPropertyPredicateDto(
                null, "Width", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Number, "40", null, null, false))
        };

        var result = Assert.IsType<WaitForResult>(await endpoint.HandleAsync(
            Request("waitFor", request), CancellationToken.None));

        Assert.Equal("40", result.Observed.PropertyValue?.Text);
        Assert.True(roots.CallCount >= 2);
        GC.KeepAlive(button);
    }

    [Fact]
    public async Task WaitFor_Property_Timeout_Should_Report_The_Final_Existing_Value()
    {
        await using var fixture = new WpfStaFixture();
        var button = await fixture.InvokeAsync(() => new Button { Name = "target", Width = 20 });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher), new StaticRoots(button));
        var request = Wait("target", WaitCondition.Property, timeoutMs: 30) with
        {
            Property = new WaitPropertyPredicateDto(
                null, "Width", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Number, "40", null, null, false))
        };

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            endpoint.HandleAsync(Request("waitFor", request), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        var details = Assert.IsType<WaitTimeoutDetailsDto>(exception.Details);
        Assert.Equal(30, details.TimeoutMs);
        // A real deadline can expire after one probe. Exact poll counts are covered by
        // WaitForCoordinatorTests with a fake clock.
        Assert.True(details.PollCount >= 1);
        Assert.True(details.FinalObserved.Exists);
        Assert.Equal(1, details.FinalObserved.TotalMatches);
        Assert.Equal("20", details.FinalObserved.PropertyValue?.Text);
        Assert.Empty(details.FinalObserved.Candidates);
    }

    [Fact]
    public async Task WaitFor_Ambiguous_Timeout_Should_Report_Bounded_Final_Candidates()
    {
        await using var fixture = new WpfStaFixture();
        var panel = await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel();
            panel.Children.Add(new Button { Name = "duplicate", Content = "first" });
            panel.Children.Add(new Button { Name = "duplicate", Content = "second" });
            return panel;
        });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher), new StaticRoots(panel));

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            endpoint.HandleAsync(
                Request("waitFor", Wait("duplicate", WaitCondition.Exists, timeoutMs: 30)),
                CancellationToken.None));

        var details = Assert.IsType<WaitTimeoutDetailsDto>(exception.Details);
        Assert.False(details.FinalObserved.Exists);
        Assert.Equal(2, details.FinalObserved.TotalMatches);
        Assert.Collection(
            details.FinalObserved.Candidates,
            candidate => Assert.Equal("duplicate", candidate.Name),
            candidate => Assert.Equal("duplicate", candidate.Name));
    }

    [Fact]
    public async Task WaitFor_NotExists_Should_Treat_A_Strongly_Retained_Detached_Exact_Reference_As_Absent()
    {
        await using var fixture = new WpfStaFixture();
        var (panel, button) = await fixture.InvokeAsync(() =>
        {
            var button = new Button { Name = "target" };
            var panel = new StackPanel { Children = { button } };
            return (panel, button);
        });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher), new StaticRoots(panel));
        var search = Assert.IsType<SearchResult>(await endpoint.HandleAsync(
            Request("search", new SearchRequest { Name = "target" }), CancellationToken.None));
        var reference = new NodeRef(search.SnapshotId, Assert.Single(search.Matches).NodeId);
        await fixture.InvokeAsync(() =>
        {
            panel.Children.Remove(button);
            return 0;
        });

        var result = Assert.IsType<WaitForResult>(await endpoint.HandleAsync(
            Request("waitFor", new WaitForRequest
            {
                Target = Target(reference),
                Condition = WaitCondition.NotExists,
                TimeoutMs = 100,
                PollIntervalMs = 10,
            }),
            CancellationToken.None));

        Assert.False(result.Observed.Exists);
        Assert.Equal(0, result.Observed.TotalMatches);
        GC.KeepAlive(button);
    }

    [Fact]
    public async Task WaitFor_Should_Bound_A_Dispatcher_Queue_Stall_By_The_Wait_Deadline()
    {
        await using var fixture = new WpfStaFixture();
        var button = await fixture.InvokeAsync(() => new Button { Name = "target" });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher), new StaticRoots(button));
        _ = fixture.Dispatcher.BeginInvoke(
            DispatcherPriority.Send,
            () => Thread.Sleep(250));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            Request("waitFor", Wait("target", WaitCondition.Exists, timeoutMs: 40)),
            CancellationToken.None));

        stopwatch.Stop();
        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(200), stopwatch.Elapsed.ToString());
        GC.KeepAlive(button);
    }

    [Fact]
    public async Task GetCapabilities_Should_Return_The_Same_Capability_Table()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var result = Assert.IsType<CapabilitiesDto>(await endpoint.HandleAsync(
            new JsonRpcRequest { Method = "getCapabilities" }, CancellationToken.None));

        Assert.Equal(
            JsonSerializer.Serialize(endpoint.BuildCapabilities(), InspectorJson.Options),
            JsonSerializer.Serialize(result, InspectorJson.Options));
    }

    [Theory]
    [InlineData("pseudoClass")]
    [InlineData("getPseudoClasses")]
    public async Task A_Known_Disabled_Method_Should_Report_UnsupportedCapability(string method)
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            new JsonRpcRequest { Method = method }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
        Assert.Contains("pseudo-class", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_Unknown_Method_Should_Report_MethodNotFound()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            new JsonRpcRequest { Method = "not-real" }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.MethodNotFound, exception.Code);
    }

    [Fact]
    public async Task Enabled_Tree_Routes_Should_Deserialize_And_Dispatch_Through_The_Endpoint()
    {
        await using var fixture = new WpfStaFixture();
        var root = await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel { Name = "panel" };
            panel.Children.Add(new Button { Name = "ok", Content = "Hello" });
            return panel;
        });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher),
            new StaticRoots(root));

        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest()), CancellationToken.None));
        var button = tree.Roots[0].Children!.Single();

        var ancestors = Assert.IsType<AncestorsResult>(await endpoint.HandleAsync(
            Request("getAncestors", new TargetRequest { Target = Target(new NodeRef(tree.SnapshotId, button.NodeId)) }),
            CancellationToken.None));
        Assert.Equal("panel", ancestors.Ancestors[0].Name);

        var search = Assert.IsType<SearchResult>(await endpoint.HandleAsync(
            Request("search", new SearchRequest { Name = "ok" }), CancellationToken.None));
        Assert.Single(search.Matches);
    }

    [Fact]
    public async Task Enabled_Value_Routes_Should_Read_And_Write_Through_The_Endpoint()
    {
        await using var fixture = new WpfStaFixture();
        var root = await fixture.InvokeAsync(() =>
        {
            var button = new Button { Name = "target", Width = 20, DataContext = new { Name = "Ada" } };
            button.SetBinding(FrameworkElement.TagProperty, new Binding("Name"));
            button.Resources["accent"] = "blue";
            return button;
        });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher),
            new StaticRoots(root));
        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest()), CancellationToken.None));
        var nodeRef = new NodeRef(tree.SnapshotId, tree.Roots[0].NodeId);
        var locator = new TargetDto { Name = "target" };

        var props = Assert.IsType<PropsResult>(await endpoint.HandleAsync(
            Request("getProps", new PropsRequest { Target = locator, Filter = "Width" }),
            CancellationToken.None));
        Assert.Contains(props.Properties, property => property.Name == "Width");

        var set = Assert.IsType<SetPropResult>(await endpoint.HandleAsync(
            Request("setProp", new SetPropRequest
            {
                Target = locator,
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "40", null, null, false),
            }),
            CancellationToken.None));
        Assert.Equal("40", set.EffectiveValue.Text);

        Assert.IsType<StylesResult>(await endpoint.HandleAsync(
            Request("getStyles", new TargetRequest { Target = Target(nodeRef) }), CancellationToken.None));
        var bindings = Assert.IsType<BindingsResult>(await endpoint.HandleAsync(
            Request(ProtocolMethods.GetBindings, new TargetRequest { Target = Target(nodeRef) }), CancellationToken.None));
        Assert.Equal("active", Assert.Single(bindings.Bindings).Status);
        var resources = Assert.IsType<ResourcesResult>(await endpoint.HandleAsync(
            Request("getResources", new ResourcesRequest { Target = Target(nodeRef) }),
            CancellationToken.None));
        Assert.Contains(resources.Resources, resource => resource.Key == "accent");
        var nextTree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest()), CancellationToken.None));
        Assert.Equal(tree.SnapshotId + 1, nextTree.SnapshotId);
    }

    [Fact]
    public async Task Enabled_Media_Routes_Should_Capture_And_Open_Enumerated_Assets()
    {
        await using var fixture = new WpfStaFixture();
        HwndSource? source = null;
        try
        {
            var root = await fixture.InvokeAsync(() =>
            {
                source = new HwndSource(new HwndSourceParameters("endpoint-media")
                {
                    Width = 4,
                    Height = 4,
                    WindowStyle = 0,
                })
                {
                    RootVisual = new Border { Width = 4, Height = 4 },
                };
                return (Border)source.RootVisual;
            });
            var payload = new byte[] { 1, 2, 3 };
            var assets = new WpfAssetService(
                typeof(WpfInspectorEndpoint).Assembly,
                () => [typeof(WpfInspectorEndpointTests).Assembly],
                _ => new MemoryStream(payload, writable: false));
            var endpoint = new WpfInspectorEndpoint(
                new WpfDispatcher(fixture.Dispatcher),
                new StaticRoots(root),
                assets);

            var screenshot = Assert.IsType<ScreenshotResult>(await endpoint.HandleAsync(
                Request("screenshot", new ScreenshotRequest()), CancellationToken.None));
            Assert.Equal("png", screenshot.Format);

            var listed = Assert.IsType<AssetsResult>(await endpoint.HandleAsync(
                Request("getAssets", new { }), CancellationToken.None));
            var uri = Assert.Single(
                listed.Assets,
                asset => asset.EndsWith("fixture.txt", StringComparison.Ordinal));
            var opened = Assert.IsType<OpenAssetResult>(await endpoint.HandleAsync(
                Request("openAsset", new OpenAssetRequest { Uri = uri }), CancellationToken.None));
            Assert.Equal(payload, opened.Data);
        }
        finally
        {
            await fixture.InvokeAsync(() =>
            {
                source?.Dispose();
                return 0;
            });
        }
    }

    [Fact]
    public async Task Enabled_Interaction_Routes_Should_Input_Act_And_Advertise_From_Props()
    {
        await using var fixture = new WpfStaFixture();
        HwndSource? source = null;
        var routed = false;
        var clicked = false;
        try
        {
            var root = await fixture.InvokeAsync(() =>
            {
                var button = new Button { Name = "go", Width = 30, Height = 20, Content = "Go" };
                button.AddHandler(Mouse.MouseDownEvent,
                    new MouseButtonEventHandler((_, _) => routed = true), handledEventsToo: true);
                button.Click += (_, _) => clicked = true;
                source = new HwndSource(new HwndSourceParameters("endpoint-interaction")
                {
                    Width = 30,
                    Height = 20,
                    WindowStyle = 0,
                }) { RootVisual = button };
                button.Measure(new Size(30, 20));
                button.Arrange(new Rect(0, 0, 30, 20));
                return button;
            });
            var endpoint = new WpfInspectorEndpoint(
                new WpfDispatcher(fixture.Dispatcher),
                new StaticRoots(root));
            var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
                Request("getTree", new TreeRequest()), CancellationToken.None));
            var nodeRef = new NodeRef(tree.SnapshotId, tree.Roots[0].NodeId);

            Assert.IsType<InputResult>(await endpoint.HandleAsync(
                Request("input", new InputRequest { Target = Target(nodeRef), Kind = "click" }),
                CancellationToken.None));
            Assert.IsType<ActionResult>(await endpoint.HandleAsync(
                Request("invokeAction", new ActionRequest { Target = Target(nodeRef), Pattern = "invoke" }),
                CancellationToken.None));
            var props = Assert.IsType<PropsResult>(await endpoint.HandleAsync(
                Request("getProps", new PropsRequest { Target = Target(nodeRef) }), CancellationToken.None));

            Assert.True(routed);
            Assert.Contains("invoke", props.Patterns);
            Assert.Contains("command", props.Patterns);
            await fixture.Dispatcher.InvokeAsync(
                () => Assert.True(clicked),
                DispatcherPriority.ApplicationIdle).Task;
        }
        finally
        {
            await fixture.InvokeAsync(() =>
            {
                source?.Dispose();
                return 0;
            });
        }
    }

    [Fact]
    public void Package_Should_Target_Net8_Windows()
    {
        var assembly = typeof(WpfInspectorEndpoint).Assembly;
        var framework = assembly.GetCustomAttribute<TargetFrameworkAttribute>();
        var platform = assembly.GetCustomAttributes(typeof(TargetPlatformAttribute), inherit: false)
            .Cast<TargetPlatformAttribute>()
            .Single();

        Assert.Equal(".NETCoreApp,Version=v8.0", framework!.FrameworkName);
        Assert.StartsWith("Windows", platform.PlatformName, StringComparison.OrdinalIgnoreCase);
    }

    private static JsonRpcRequest Request(string method, object parameters)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(parameters, InspectorJson.Options),
        };

    private static TargetDto Target(NodeRef reference)
        => new() { SnapshotId = reference.SnapshotId, NodeId = reference.NodeId };

    private sealed class StaticRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }

    private sealed class SchedulingRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public Action? OnFirstRead { get; init; }
        public int CallCount { get; private set; }

        public IReadOnlyList<DependencyObject> GetRoots()
        {
            if (++CallCount == 1) OnFirstRead?.Invoke();
            return roots;
        }
    }

    private static WaitForRequest Wait(
        string name,
        WaitCondition condition,
        int timeoutMs = 500)
        => new()
        {
            Target = new TargetDto { Name = name },
            Condition = condition,
            TimeoutMs = timeoutMs,
            PollIntervalMs = 10,
        };
}
