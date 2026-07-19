using Avalonia.Controls;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using XamlMcp.Tests.Nodes;
using Xunit;

namespace XamlMcp.Tests.Interaction;

public class InputServiceTests
{
    private static (InputService Service, NodeRegistry Registry) CreateService(Window window)
    {
        var registry = new NodeRegistry();
        return (new InputService(registry, new ListRootsProvider(window), AvaloniaCompat.Create()),
            registry);
    }

    private static NodeRef Snapshot(NodeRegistry registry, global::Avalonia.AvaloniaObject node)
    {
        var snapshotId = registry.BeginSnapshot();
        var nodeId = registry.Record(node);
        return new NodeRef(snapshotId, nodeId);
    }

    /// <summary>Pointer events hit-test the rendered scene; tick the headless render timer the
    /// same way <c>InputCompatTests</c> does (a live app's render loop ticks continuously).</summary>
    private static void RenderTick()
    {
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task Calling_Input_Click_On_A_Button_Ref_Should_Raise_Click()
    {
        var (clicks, result) = await HeadlessFixture.Dispatch(async () =>
        {
            var button = new Button { Width = 120, Height = 32, Content = "go" };
            var seen = 0;
            button.Click += (_, _) => seen++;
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            RenderTick();

            var (service, registry) = CreateService(window);
            var response = await service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, button),
                Kind = "click",
            });

            window.Close();
            return (seen, response);
        });

        Assert.Equal(1, clicks);
        Assert.Equal("routed", result.Mechanism);
        Assert.Equal("Button", result.TargetType);
    }

    [Fact]
    public async Task Calling_Input_Type_On_A_TextBox_Should_Insert_Text()
    {
        var text = await HeadlessFixture.Dispatch(async () =>
        {
            var textBox = new TextBox { Width = 160 };
            var window = new Window { Width = 200, Height = 100, Content = textBox };
            window.Show();
            RenderTick();
            textBox.Focus();

            var (service, registry) = CreateService(window);
            await service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, textBox),
                Kind = "type",
                Text = "hello",
            });

            var typed = textBox.Text;
            window.Close();
            return typed;
        });

        Assert.Equal("hello", text);
    }

    [Fact]
    public async Task Calling_Input_Click_By_Position_Should_Hit_Test_The_Root()
    {
        var (clicks, result) = await HeadlessFixture.Dispatch(async () =>
        {
            var button = new Button { Content = "go" }; // fills the window content area
            var seen = 0;
            button.Click += (_, _) => seen++;
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            RenderTick();

            var (service, _) = CreateService(window);
            var response = await service.InputAsync(new InputRequest { Kind = "click", X = 100, Y = 50 });

            window.Close();
            return (seen, response);
        });

        Assert.Equal(1, clicks);
        // Position-based attribution reports the innermost hit element - for a templated Button
        // that is a template child (AccessText on the current lines), whose exact type is
        // template detail; only assert something was attributed.
        Assert.NotNull(result.TargetType);
    }

    // M12 matrix finding: pointer input hit-tests the compositor's SERVER-side scene, which only
    // reflects UI state after a commit is applied (a render tick). A mutation followed immediately
    // by a click - the settleMs:0 rapid sequence the README explicitly recommends - can therefore
    // hit-test the PRE-mutation scene and silently route the click to a stale element. Live
    // symptom: switch TabControl page, right-click a control on the new page, the click lands on
    // the old page's element and nothing happens.
    [Fact]
    public async Task Calling_Input_Click_After_An_Unsettled_Visual_Change_Should_Hit_The_Fresh_Scene()
    {
        var (staleClicks, freshClicks) = await HeadlessFixture.Dispatch(async () =>
        {
            var staleButton = new Button { Content = "stale" };
            var freshButton = new Button { Content = "fresh", IsVisible = false };
            var stale = 0;
            var fresh = 0;
            staleButton.Click += (_, _) => stale++;
            freshButton.Click += (_, _) => fresh++;
            // Both fill the window; freshButton is later in the Panel so it sits on top once visible.
            var window = new Window
            {
                Width = 200,
                Height = 100,
                Content = new global::Avalonia.Controls.Grid { Children = { staleButton, freshButton } },
            };
            window.Show();
            RenderTick(); // committed scene: staleButton visible, freshButton not

            staleButton.IsVisible = false;
            freshButton.IsVisible = true;
            // Layout/dispatcher jobs run, but NO render tick: the server scene still shows the
            // pre-mutation state - exactly the state after a settleMs:0 mutating call.
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var (service, registry) = CreateService(window);
            await service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, freshButton),
                Kind = "click",
            });

            window.Close();
            return (stale, fresh);
        });

        Assert.Equal(0, staleClicks);
        Assert.Equal(1, freshClicks);
    }

    [Fact]
    public async Task Calling_Input_Key_Press_Should_Raise_KeyDown_And_KeyUp()
    {
        var (downs, ups) = await HeadlessFixture.Dispatch(async () =>
        {
            var textBox = new TextBox { Width = 160 };
            var seenDowns = new List<global::Avalonia.Input.Key>();
            var seenUps = new List<global::Avalonia.Input.Key>();
            textBox.KeyDown += (_, e) => seenDowns.Add(e.Key);
            textBox.KeyUp += (_, e) => seenUps.Add(e.Key);
            var window = new Window { Width = 200, Height = 100, Content = textBox };
            window.Show();
            RenderTick();

            var (service, registry) = CreateService(window);
            await service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, textBox),
                Kind = "key",
                Key = "A",
                Direction = "press",
            });

            window.Close();
            return (seenDowns, seenUps);
        });

        Assert.Equal([global::Avalonia.Input.Key.A], downs);
        Assert.Equal([global::Avalonia.Input.Key.A], ups);
    }

    [Fact]
    public async Task Calling_Input_Key_On_A_Detached_Node_Should_Report_Invalid_Query()
    {
        var exception = await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            var detached = new TextBox(); // never attached to any TopLevel

            var (service, registry) = CreateService(window);
            var thrown = await Record.ExceptionAsync(() => service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, detached),
                Kind = "key",
                Key = "A",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
    }

    [Fact]
    public async Task Calling_Input_With_A_Numeric_Key_Should_Report_Invalid_Query()
    {
        // Enum.TryParse accepts any numeric string ("999") even when no such Key exists -
        // undefined values must not reach the routed/raw pipelines.
        var exception = await HeadlessFixture.Dispatch(async () =>
        {
            var textBox = new TextBox { Width = 160 };
            var window = new Window { Width = 200, Height = 100, Content = textBox };
            window.Show();

            var (service, registry) = CreateService(window);
            var thrown = await Record.ExceptionAsync(() => service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, textBox),
                Kind = "key",
                Key = "999",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
    }

    [Fact]
    public async Task Calling_Input_With_An_Unknown_Mechanism_Should_Report_It_Before_Ref_Resolution()
    {
        // The pre-hit-test scene flush resolves the ref's root; mechanism validation must come
        // first so a bad mechanism reports itself, not whatever the ref happens to throw.
        var exception = await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            var detached = new TextBox(); // a ref problem must not mask the mechanism error

            var (service, registry) = CreateService(window);
            var thrown = await Record.ExceptionAsync(() => service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, detached),
                Kind = "click",
                Mechanism = "bogus",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
        Assert.Contains("Unknown input mechanism", rpcException.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Calling_Raw_Wheel_With_A_Bad_Ref_Should_Report_Unsupported_Before_Ref_Resolution()
    {
        // Raw-only rejections (raw wheel is never supported) must precede the scene flush's
        // root resolution, or a detached/stale ref masks the capability error.
        var exception = await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            var detached = new TextBox(); // never attached to any TopLevel

            var (service, registry) = CreateService(window);
            var thrown = await Record.ExceptionAsync(() => service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, detached),
                Kind = "wheel",
                DeltaY = 1,
                Mechanism = "raw",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.UnsupportedCapability, rpcException.Code);
    }

    [Fact]
    public async Task Calling_Input_With_An_Unknown_Kind_Should_Report_Invalid_Query()
    {
        var exception = await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();

            var (service, _) = CreateService(window);
            var thrown = await Record.ExceptionAsync(
                () => service.InputAsync(new InputRequest { Kind = "hover", X = 10, Y = 10 }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
    }

    [Fact]
    public async Task Calling_Input_Move_Should_Raise_PointerMoved_On_The_Hit_Element()
    {
        var moves = await HeadlessFixture.Dispatch(async () =>
        {
            var button = new Button { Content = "go" }; // fills the window content area
            var seen = 0;
            button.PointerMoved += (_, _) => seen++;
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            RenderTick();

            var (service, registry) = CreateService(window);
            var result = await service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, button),
                Kind = "move",
            });
            Assert.Equal("routed", result.Mechanism);

            window.Close();
            return seen;
        });

        Assert.Equal(1, moves);
    }

    [Fact]
    public async Task Calling_Input_Wheel_Should_Raise_PointerWheelChanged_With_The_Delta()
    {
        var deltas = await HeadlessFixture.Dispatch(async () =>
        {
            var button = new Button { Content = "go" };
            var seen = new List<global::Avalonia.Vector>();
            button.PointerWheelChanged += (_, e) => seen.Add(e.Delta);
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            RenderTick();

            var (service, registry) = CreateService(window);
            await service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, button),
                Kind = "wheel",
                DeltaY = -3,
            });

            window.Close();
            return seen;
        });

        Assert.Equal([new global::Avalonia.Vector(0, -3)], deltas);
    }

    [Fact]
    public async Task Calling_Raw_Click_Should_Go_Through_The_Real_Input_Pipeline()
    {
        var (clicks, result) = await HeadlessFixture.Dispatch(async () =>
        {
            var button = new Button { Content = "go" }; // fills the window content area
            var seen = 0;
            button.Click += (_, _) => seen++;
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            RenderTick();

            var (service, _) = CreateService(window);
            var response = await service.InputAsync(new InputRequest
            {
                Kind = "click",
                X = 100,
                Y = 50,
                Mechanism = "raw",
            });

            window.Close();
            return (seen, response);
        });

        Assert.Equal(1, clicks);
        Assert.Equal("raw", result.Mechanism);
        Assert.Equal("Window", result.TargetType);
    }

    [Fact]
    public async Task Calling_Raw_Type_Should_Insert_Text_Via_The_Real_Pipeline()
    {
        var text = await HeadlessFixture.Dispatch(async () =>
        {
            var textBox = new TextBox { Width = 160 };
            var window = new Window { Width = 200, Height = 100, Content = textBox };
            window.Show();
            RenderTick();
            textBox.Focus();

            var (service, registry) = CreateService(window);
            await service.InputAsync(new InputRequest
            {
                Ref = Snapshot(registry, textBox),
                Kind = "type",
                Text = "raw!",
                Mechanism = "raw",
            });

            var typed = textBox.Text;
            window.Close();
            return typed;
        });

        Assert.Equal("raw!", text);
    }

    [Fact]
    public async Task Calling_Raw_Wheel_Should_Report_Unsupported_Capability()
    {
        var exception = await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();

            var (service, _) = CreateService(window);
            var thrown = await Record.ExceptionAsync(() => service.InputAsync(new InputRequest
            {
                Kind = "wheel",
                X = 10,
                Y = 10,
                DeltaY = 1,
                Mechanism = "raw",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.UnsupportedCapability, rpcException.Code);
    }

    [Fact]
    public void Calling_Raw_Input_When_The_Shim_Is_Unresolved_Should_Report_Unsupported_Capability()
    {
        var unavailable = new CompatCapabilities(
            AvaloniaVersion: "11.3.18.0", RawInput: false, StyleDiagnostics: true, Failures: []);

        var exception = Record.Exception(() => InputService.EnsureRawInputAvailable(unavailable));

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.UnsupportedCapability, rpcException.Code);
    }

    [Fact]
    public async Task Calling_Input_By_Position_Without_Coordinates_Should_Report_Invalid_Query()
    {
        var exception = await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();

            var (service, _) = CreateService(window);
            var thrown = await Record.ExceptionAsync(
                () => service.InputAsync(new InputRequest { Kind = "click" }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
    }
}
