using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Logging;
using Avalonia.Threading;
using XamlMcp.Agent.Hosting;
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
    [Fact]
    public async Task Failure_Monitor_Should_Start_On_First_Failures_Query()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));
        var previous = Logger.Sink;
        var scope = service.BeginAttachment();

        try
        {
            Assert.Same(previous, Logger.Sink);

            await service.HandleAsync(
                Request(ProtocolMethods.GetFailures, new FailuresRequest()),
                CancellationToken.None);

            Assert.NotSame(previous, Logger.Sink);
        }
        finally
        {
            scope.Dispose();
        }

        Assert.Same(previous, Logger.Sink);
    }

    [Fact]
    public async Task Screenshot_With_Locator_NodeMap_Should_Own_Exactly_One_Fresh_Snapshot()
    {
        var result = await HeadlessFixture.Dispatch(async () =>
        {
            var root = new Border { Name = "CaptureRoot", Width = 40, Height = 30 };
            var window = new Window { Width = 40, Height = 30, Content = root };
            window.Show();
            try
            {
                var service = CreateService(new ListRootsProvider(window));
                return Assert.IsType<ScreenshotResult>(await service.HandleAsync(
                    Request(ProtocolMethods.Screenshot, new ScreenshotRequest
                    {
                        Target = new TargetDto { Name = "CaptureRoot" },
                        IncludeNodeMap = true,
                    }), CancellationToken.None));
            }
            finally
            {
                window.Close();
            }
        });

        Assert.True(result.SnapshotId > 0);
        Assert.All(result.NodeMap!, entry => Assert.Equal(result.SnapshotId, entry.Reference.SnapshotId));
    }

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
            ["waitFor"] = "wait-for",
            ["pseudoClass"] = "pseudo-class",
            ["getPseudoClasses"] = "pseudo-classes",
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
            ["props.sourceLocation"] = true,
            ["set-prop"] = true,
            ["styles"] = tools["styles"],
            ["bindings"] = tools["bindings"],
            ["failures"] = true,
            ["input"] = true,
            ["input-raw"] = tools["input-raw"],
            ["input-routed"] = true,
            ["action"] = true,
            ["action.command"] = true,
            ["assets"] = true,
            ["open-asset"] = true,
            ["resources"] = true,
            ["screenshot"] = true,
            ["screenshot.nodeMap"] = true,
            ["wait-for"] = true,
            ["hit-test"] = true,
            ["pseudo-class"] = true,
            ["pseudo-classes"] = true,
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
    public async Task WaitFor_Exists_Should_Observe_A_Dispatcher_Scheduled_Node_After_The_First_Poll()
    {
        var (service, roots, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel();
            var window = new Window { Content = panel };
            window.Show();
            var roots = new SchedulingRootsProvider(window)
            {
                OnFirstRead = () => Dispatcher.UIThread.Post(
                    () => panel.Children.Add(new Button { Name = "late" }))
            };
            return (CreateService(roots), roots, (Action)window.Close);
        });

        var result = Assert.IsType<WaitForResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("waitFor", Wait("late", WaitCondition.Exists)), CancellationToken.None)));

        Assert.True(result.Satisfied);
        Assert.True(result.Observed.Exists);
        Assert.NotNull(result.Reference);
        Assert.True(roots.CallCount >= 2);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Visible_Should_Observe_A_Dispatcher_Scheduled_Visibility_Change_After_The_First_Poll()
    {
        var (service, roots, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "target", IsVisible = false };
            var window = new Window { Content = button };
            window.Show();
            var roots = new SchedulingRootsProvider(window)
            {
                OnFirstRead = () => Dispatcher.UIThread.Post(() => button.IsVisible = true)
            };
            return (CreateService(roots), roots, (Action)window.Close);
        });

        var result = Assert.IsType<WaitForResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("waitFor", Wait("target", WaitCondition.Visible)), CancellationToken.None)));

        Assert.True(result.Observed.Visible);
        Assert.True(roots.CallCount >= 2);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Property_Should_Observe_A_Dispatcher_Scheduled_Value_After_The_First_Poll()
    {
        var (service, roots, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "target", Width = 20 };
            var window = new Window { Content = button };
            window.Show();
            var roots = new SchedulingRootsProvider(window)
            {
                OnFirstRead = () => Dispatcher.UIThread.Post(() => button.Width = 40)
            };
            return (CreateService(roots), roots, (Action)window.Close);
        });
        var request = Wait("target", WaitCondition.Property) with
        {
            Property = new WaitPropertyPredicateDto(
                null, "Width", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Number, "40", null, null, false))
        };

        var result = Assert.IsType<WaitForResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(Request("waitFor", request), CancellationToken.None)));

        Assert.Equal("40", result.Observed.PropertyValue?.Text);
        Assert.True(roots.CallCount >= 2);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Property_Timeout_Should_Report_The_Final_Existing_Value()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button { Name = "target", Width = 20 } };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });
        var request = Wait("target", WaitCondition.Property, timeoutMs: 30) with
        {
            Property = new WaitPropertyPredicateDto(
                null, "Width", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Number, "40", null, null, false))
        };

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            HeadlessFixture.Dispatch(async () =>
                await service.HandleAsync(Request("waitFor", request), CancellationToken.None)));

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
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Ambiguous_Timeout_Should_Report_Bounded_Final_Candidates()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel
            {
                Children =
                {
                    new Button { Name = "duplicate", Content = "first" },
                    new Button { Name = "duplicate", Content = "second" },
                }
            };
            var window = new Window { Content = panel };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            HeadlessFixture.Dispatch(async () =>
                await service.HandleAsync(
                    Request("waitFor", Wait("duplicate", WaitCondition.Exists, timeoutMs: 30)),
                    CancellationToken.None)));

        var details = Assert.IsType<WaitTimeoutDetailsDto>(exception.Details);
        Assert.False(details.FinalObserved.Exists);
        Assert.Equal(2, details.FinalObserved.TotalMatches);
        Assert.Collection(
            details.FinalObserved.Candidates,
            candidate => Assert.Equal("duplicate", candidate.Name),
            candidate => Assert.Equal("duplicate", candidate.Name));
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Scoped_Locator_Should_Poll_Until_The_Scope_Appears()
    {
        var (service, roots, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel();
            var window = new Window { Content = panel };
            window.Show();
            var roots = new SchedulingRootsProvider(window)
            {
                OnFirstRead = () => Dispatcher.UIThread.Post(() => panel.Children.Add(
                    new StackPanel
                    {
                        Name = "dialog",
                        Children = { new Button { Name = "save" } },
                    }))
            };
            return (CreateService(roots), roots, (Action)window.Close);
        });
        var request = Wait("save", WaitCondition.Exists) with
        {
            Target = new TargetDto
            {
                Name = "save",
                Within = new TargetDto { Name = "dialog" },
            },
        };

        var result = Assert.IsType<WaitForResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(Request("waitFor", request), CancellationToken.None)));

        Assert.True(result.Satisfied);
        Assert.True(roots.CallCount >= 2);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_NotExists_Should_Treat_A_Stale_Exact_Reference_As_Absent()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button { Name = "target" } };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });
        var tree = Assert.IsType<TreeResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("getTree", new TreeRequest { Depth = 1 }), CancellationToken.None)));
        var reference = new NodeRef(tree.SnapshotId, tree.Roots[0].NodeId);
        for (var index = 0; index < 4; index++)
        {
            await HeadlessFixture.Dispatch(async () =>
                await service.HandleAsync(
                    Request("getTree", new TreeRequest { Depth = 1 }), CancellationToken.None));
        }
        var request = new WaitForRequest
        {
            Target = new TargetDto { SnapshotId = reference.SnapshotId, NodeId = reference.NodeId },
            Condition = WaitCondition.NotExists,
            TimeoutMs = 100,
            PollIntervalMs = 10,
        };

        var result = Assert.IsType<WaitForResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(Request("waitFor", request), CancellationToken.None)));

        Assert.True(result.Satisfied);
        Assert.False(result.Observed.Exists);
        Assert.Equal(0, result.Observed.TotalMatches);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_NotExists_Should_Treat_A_Strongly_Retained_Detached_Exact_Reference_As_Absent()
    {
        var (service, button, window) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "target" };
            var window = new Window { Content = button };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), button, window);
        });
        var search = Assert.IsType<SearchResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("search", new SearchRequest { Name = "target" }), CancellationToken.None)));
        var reference = new NodeRef(search.SnapshotId, Assert.Single(search.Matches).NodeId);
        await HeadlessFixture.Dispatch(() =>
        {
            window.Content = null;
            return 0;
        });

        var result = Assert.IsType<WaitForResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("waitFor", new WaitForRequest
                {
                    Target = new TargetDto
                    {
                        SnapshotId = reference.SnapshotId,
                        NodeId = reference.NodeId,
                    },
                    Condition = WaitCondition.NotExists,
                    TimeoutMs = 100,
                    PollIntervalMs = 10,
                }),
                CancellationToken.None)));

        Assert.False(result.Observed.Exists);
        Assert.Equal(0, result.Observed.TotalMatches);
        GC.KeepAlive(button);
        await HeadlessFixture.Dispatch(() => { window.Close(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Should_Bound_A_Dispatcher_Queue_Stall_By_The_Wait_Deadline()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button { Name = "target" } };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            HeadlessFixture.Dispatch(async () =>
            {
                Dispatcher.UIThread.Post(() => Thread.Sleep(250), DispatcherPriority.Send);
                return await service.HandleAsync(
                    Request("waitFor", Wait("target", WaitCondition.Exists, timeoutMs: 40)),
                    CancellationToken.None).ConfigureAwait(false);
            }));

        stopwatch.Stop();
        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        // The headless session itself cannot complete the outer Dispatch until the synthetic UI
        // stall returns; the typed timeout proves the inner wait deadline won instead of accepting
        // the late successful probe. Keep a coarse wall bound to catch a leaked 5 s dispatcher cap.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(500), stopwatch.Elapsed.ToString());
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Ambiguous_Polls_Should_Not_Evict_A_Previously_Issued_Reference()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel
            {
                Name = "root",
                Children =
                {
                    new Button { Name = "duplicate" },
                    new Button { Name = "duplicate" },
                },
            };
            var window = new Window { Content = panel };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });
        var tree = Assert.IsType<TreeResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("getTree", new TreeRequest { Depth = 1 }), CancellationToken.None)));
        var retained = new NodeRef(tree.SnapshotId, tree.Roots[0].NodeId);

        await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("waitFor", Wait("duplicate", WaitCondition.Exists, timeoutMs: 50)),
                CancellationToken.None)));

        var resolved = Assert.IsType<TreeResult>(await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(
                Request("getTree", new TreeRequest
                {
                    Target = new TargetDto { SnapshotId = retained.SnapshotId, NodeId = retained.NodeId },
                    Depth = 0,
                }),
                CancellationToken.None)));
        Assert.Single(resolved.Roots);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task WaitFor_Uses_Effective_Avalonia_Visibility_And_Enabled_State()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "target" };
            var parent = new StackPanel { IsVisible = false, IsEnabled = false, Children = { button } };
            var window = new Window { Content = parent };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });

        foreach (var condition in new[] { WaitCondition.Visible, WaitCondition.Enabled })
        {
            var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
                HeadlessFixture.Dispatch(async () => await service.HandleAsync(
                    Request("waitFor", Wait("target", condition, timeoutMs: 30)), CancellationToken.None)));
            var details = Assert.IsType<WaitTimeoutDetailsDto>(exception.Details);
            Assert.Equal(false, condition == WaitCondition.Visible
                ? details.FinalObserved.Visible
                : details.FinalObserved.Enabled);
        }

        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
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
    public async Task Locator_Mutation_Should_Resolve_The_Target_Once()
    {
        var (service, roots, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button { Name = "ok", Width = 20 } };
            window.Show();
            var roots = new CountingRootsProvider(window);
            return (CreateService(roots), roots, (Action)window.Close);
        });

        var result = await HeadlessFixture.Dispatch(async () =>
            await service.HandleAsync(Request("setProp", new SetPropRequest
            {
                Target = new TargetDto { Name = "ok" },
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "40", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            }), CancellationToken.None));

        Assert.IsType<SetPropResult>(result);
        Assert.Equal(1, roots.CallCount);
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
        Assert.True(capabilities.Tools["screenshot.nodeMap"]);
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
    public async Task GetPseudoClasses_Should_Round_Trip_Through_The_Wire_Method()
    {
        var result = await HeadlessFixture.Dispatch(async () =>
        {
            var checkBox = new CheckBox { Name = "check", IsChecked = true };
            var window = new Window { Content = checkBox };
            window.Show();
            try
            {
                var service = CreateService(new ListRootsProvider(window));
                return await service.HandleAsync(Request(
                    ProtocolMethods.GetPseudoClasses,
                    new TargetRequest { Target = new TargetDto { Name = "check" } }), CancellationToken.None);
            }
            finally
            {
                window.Close();
            }
        });

        var classes = Assert.IsType<PseudoClassesResult>(result);
        Assert.Contains(new PseudoClassDto(":checked", true, true), classes.PseudoClasses);
        Assert.Contains(new PseudoClassDto(":unchecked", false, true), classes.PseudoClasses);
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
        Assert.Equal("OneWay", Assert.Single(bindings.Bindings).Mode);
        Assert.DoesNotContain(bindings.Gaps, gap => gap.Field == "bindings.mode");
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
    public async Task Failures_Should_Correlate_A_Binding_Log_To_The_Preceding_Mutation_Cursor()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "target", Width = 20 };
            var window = new Window { Content = button };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });

        using var attachment = ((IAttachmentScopedEndpoint)service).BeginAttachment();
        var result = await HeadlessFixture.Dispatch(async () =>
        {
            await service.HandleAsync(
                Request(ProtocolMethods.GetTree, new TreeRequest()),
                CancellationToken.None);
            var set = Assert.IsType<SetPropResult>(await service.HandleAsync(
                Request(ProtocolMethods.SetProp, new SetPropRequest
                {
                    Target = new TargetDto { Name = "target" },
                    Name = "Width",
                    Value = new ValueDto(ValueKind.Number, "30", null, null, false),
                }),
                CancellationToken.None));
            Assert.NotNull(set.FailureCursor);

            global::Avalonia.Logging.Logger.Sink!.Log(
                global::Avalonia.Logging.LogEventLevel.Warning,
                global::Avalonia.Logging.LogArea.Binding,
                new Button(),
                "Could not resolve property {Property}",
                "Missing");

            return Assert.IsType<FailuresResult>(await service.HandleAsync(
                Request(ProtocolMethods.GetFailures, new FailuresRequest { Cursor = set.FailureCursor }),
                CancellationToken.None));
        });

        Assert.Equal("path-error", Assert.Single(result.Entries).Category);
        Assert.True(service.BuildCapabilities().Tools["failures"]);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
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

    private sealed class CountingRootsProvider(params TopLevel[] roots) : IRootsProvider
    {
        public int CallCount { get; private set; }

        public IReadOnlyList<TopLevel> GetRoots()
        {
            CallCount++;
            return roots;
        }
    }

    private sealed class SchedulingRootsProvider(params TopLevel[] roots) : IRootsProvider
    {
        public Action? OnFirstRead { get; init; }
        public int CallCount { get; private set; }

        public IReadOnlyList<TopLevel> GetRoots()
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
