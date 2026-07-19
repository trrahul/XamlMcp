using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Interaction;

public class ActionServiceTests
{
    private static (ActionService Service, NodeRegistry Registry) CreateService()
    {
        var registry = new NodeRegistry();
        return (new ActionService(registry), registry);
    }

    private static NodeRef Snapshot(NodeRegistry registry, global::Avalonia.AvaloniaObject node)
    {
        var snapshotId = registry.BeginSnapshot();
        var nodeId = registry.Record(node);
        return new NodeRef(snapshotId, nodeId);
    }

    /// <summary>Always-executable command that records what it was executed with, for the
    /// command-slot tests. <see cref="CanExecuteValue"/> lets a test force CanExecute false.</summary>
    private sealed class RecordingCommand : ICommand
    {
        public bool Executed { get; private set; }
        public object? ExecutedWith { get; private set; }
        public bool CanExecuteValue { get; set; } = true;

        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => CanExecuteValue;

        public void Execute(object? parameter)
        {
            Executed = true;
            ExecutedWith = parameter;
        }
    }

    /// <summary>A second ICommand-typed property on the same owner, for the ambiguity test
    /// (design §8.3: the plan's exact shape for the two-slot fixture).</summary>
    private sealed class TwoCommandControl : Button
    {
        public static readonly StyledProperty<ICommand?> ExtraCommandProperty =
            AvaloniaProperty.Register<TwoCommandControl, ICommand?>("ExtraCommand");
    }

    [Fact]
    public async Task Every_Advertised_Pattern_Should_Be_Accepted_By_InvokeAction()
    {
        // Guards the discovery/dispatch round trip (design A2): a verb added to the
        // ActionPatterns table but not the InvokeAction switch is advertised yet rejected
        // as unknown. Any typed outcome except "Unknown action pattern" is acceptable here.
        var rejected = await HeadlessFixture.Dispatch(() =>
        {
            var controls = new Control[]
            {
                new Button { Content = "b" },
                new CheckBox(),
                new TextBox(),
                new Slider { Minimum = 0, Maximum = 100 },
                new Expander { Header = "h", Content = "c" },
                new ListBoxItem { Content = "i" },
                new ScrollViewer { Content = new TextBlock { Text = "s" } },
            };
            var window = new Window { Content = new StackPanel { Children = { } } };
            foreach (var control in controls)
            {
                ((StackPanel)window.Content!).Children.Add(control);
            }

            window.Show();

            var registry = new NodeRegistry();
            var properties = new global::XamlMcp.Avalonia.Values.PropertyService(registry);
            var actions = new ActionService(registry);
            var unknown = new List<string>();

            foreach (var control in controls)
            {
                var snapshotId = registry.BeginSnapshot();
                var patterns = properties.GetProps(new XamlMcp.Protocol.PropsRequest
                {
                    Ref = new NodeRef(snapshotId, registry.Record(control)),
                }).Patterns;

                foreach (var pattern in patterns)
                {
                    try
                    {
                        actions.InvokeAction(new ActionRequest
                        {
                            Ref = new NodeRef(snapshotId, registry.Record(control)),
                            Pattern = pattern,
                            Args = new ValueDto(ValueKind.String, "1", null, null, false),
                        });
                    }
                    catch (InspectorRpcException ex) when (!ex.Message.Contains("Unknown action pattern"))
                    {
                        // Typed but known: cannot-execute, read-only, missing command, etc.
                    }
                    catch (InspectorRpcException)
                    {
                        unknown.Add($"{control.GetType().Name}: {pattern}");
                    }
                }
            }

            window.Close();
            return unknown;
        });

        Assert.Empty(rejected);
    }

    [Fact]
    public async Task A_Dead_ItemsControl_Scroll_Provider_Should_Not_Be_Advertised()
    {
        // ItemsControlAutomationPeer implements IScrollProvider over a private _scroller field
        // that nothing ever populates (upstream gap, both lines), so scroll can NEVER execute on
        // such a peer - advertising it would break the A2 round trip (props advertises exactly
        // what action accepts).
        var patterns = await HeadlessFixture.Dispatch(() =>
        {
            var listBox = new ListBox { ItemsSource = new[] { "a", "b", "c" } };
            var window = new Window { Content = listBox };
            window.Show();

            var registry = new NodeRegistry();
            var properties = new global::XamlMcp.Avalonia.Values.PropertyService(registry);
            var snapshotId = registry.BeginSnapshot();
            var result = properties.GetProps(new PropsRequest
            {
                Ref = new NodeRef(snapshotId, registry.Record(listBox)),
            }).Patterns;

            window.Close();
            return result;
        });

        Assert.DoesNotContain("scroll", patterns);
    }

    [Fact]
    public async Task A_Custom_Peer_With_A_Working_Scroll_Provider_Should_Advertise_And_Dispatch_Scroll()
    {
        // The dead-scroller detection must key on the RESOLVED provider object, not the peer's
        // base type: an app peer subclassing ItemsControlAutomationPeer that forwards
        // IScrollProvider to a working object is fully functional and must round-trip.
        var (patterns, scrolledTo) = await HeadlessFixture.Dispatch(() =>
        {
            var listBox = new ScrollForwardingListBox { ItemsSource = new[] { "a", "b", "c" } };
            var window = new Window { Content = listBox };
            window.Show();

            var registry = new NodeRegistry();
            var properties = new global::XamlMcp.Avalonia.Values.PropertyService(registry);
            var actions = new ActionService(registry);

            var snapshotId = registry.BeginSnapshot();
            var advertised = properties.GetProps(new PropsRequest
            {
                Ref = new NodeRef(snapshotId, registry.Record(listBox)),
            }).Patterns;

            actions.InvokeAction(new ActionRequest
            {
                Ref = new NodeRef(snapshotId, registry.Record(listBox)),
                Pattern = "scroll",
                ScrollVertical = 40,
            });

            window.Close();
            return (advertised, listBox.Provider.SetTo);
        });

        Assert.Contains("scroll", patterns);
        Assert.Equal((-1d, 40d), scrolledTo);
    }

    private sealed class RecordingScrollProvider : global::Avalonia.Automation.Provider.IScrollProvider
    {
        public (double H, double V)? SetTo { get; private set; }
        public bool HorizontallyScrollable => true;
        public bool VerticallyScrollable => true;
        public double HorizontalScrollPercent => 0;
        public double VerticalScrollPercent => 0;
        public double HorizontalViewSize => 100;
        public double VerticalViewSize => 100;

        public void Scroll(
            global::Avalonia.Automation.Provider.ScrollAmount horizontalAmount,
            global::Avalonia.Automation.Provider.ScrollAmount verticalAmount)
        {
        }

        public void SetScrollPercent(double horizontalPercent, double verticalPercent)
            => SetTo = (horizontalPercent, verticalPercent);
    }

    private sealed class ScrollForwardingListBox : ListBox
    {
        public RecordingScrollProvider Provider { get; } = new();

        protected override global::Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
            => new ForwardingPeer(this);

        private sealed class ForwardingPeer(ScrollForwardingListBox owner)
            : global::Avalonia.Automation.Peers.ItemsControlAutomationPeer(owner)
        {
            protected override object? GetProviderCore(Type providerType)
                => providerType == typeof(global::Avalonia.Automation.Provider.IScrollProvider)
                    ? owner.Provider
                    : base.GetProviderCore(providerType);
        }
    }

    [Fact]
    public async Task Calling_Invoke_On_A_Button_Should_Raise_Click()
    {
        var (clicks, result) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "go" };
            var seen = 0;
            button.Click += (_, _) => seen++;
            var window = new Window { Content = button };
            window.Show();

            var (service, registry) = CreateService();
            var response = service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, button),
                Pattern = "invoke",
            });

            window.Close();
            return (seen, response);
        });

        Assert.Equal(1, clicks);
        Assert.Equal("invoke", result.Pattern);
        Assert.Null(result.State);
    }

    [Fact]
    public async Task Calling_Toggle_On_A_CheckBox_Should_Flip_IsChecked()
    {
        var (isChecked, result) = await HeadlessFixture.Dispatch(() =>
        {
            var checkBox = new CheckBox { IsChecked = false };
            var window = new Window { Content = checkBox };
            window.Show();

            var (service, registry) = CreateService();
            var response = service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, checkBox),
                Pattern = "toggle",
            });

            var value = checkBox.IsChecked;
            window.Close();
            return (value, response);
        });

        Assert.True(isChecked);
        Assert.Equal("toggle", result.Pattern);
        Assert.Equal("On", result.State?.Text);
    }

    [Fact]
    public async Task Calling_Value_On_A_TextBox_Should_Set_Text()
    {
        var text = await HeadlessFixture.Dispatch(() =>
        {
            var textBox = new TextBox();
            var window = new Window { Content = textBox };
            window.Show();

            var (service, registry) = CreateService();
            service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, textBox),
                Pattern = "value",
                Args = new ValueDto(ValueKind.String, "abc", null, null, false),
            });

            var value = textBox.Text;
            window.Close();
            return value;
        });

        Assert.Equal("abc", text);
    }

    [Fact]
    public async Task Calling_Command_Should_Execute_The_Bound_Command()
    {
        var (executed, executedWith) = await HeadlessFixture.Dispatch(() =>
        {
            var command = new RecordingCommand();
            var button = new Button { Command = command, CommandParameter = "42" };
            var window = new Window { Content = button };
            window.Show();

            var (service, registry) = CreateService();
            service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, button),
                Pattern = "command",
            });

            window.Close();
            return (command.Executed, command.ExecutedWith);
        });

        Assert.True(executed);
        Assert.Equal("42", executedWith);
    }

    [Fact]
    public async Task Calling_Command_When_CanExecute_Is_False_Should_Report_Cannot_Execute()
    {
        var (exception, executed) = await HeadlessFixture.Dispatch(() =>
        {
            var command = new RecordingCommand { CanExecuteValue = false };
            var button = new Button { Command = command, CommandParameter = "42" };
            var window = new Window { Content = button };
            window.Show();

            var (service, registry) = CreateService();
            var thrown = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, button),
                Pattern = "command",
            }));

            window.Close();
            return (thrown, command.Executed);
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.CannotExecute, rpcException.Code);
        Assert.False(executed);
    }

    [Fact]
    public async Task Calling_Command_With_Two_Slots_Should_Report_Ambiguous_Command()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var button = new TwoCommandControl
            {
                Command = new RecordingCommand(),
                [TwoCommandControl.ExtraCommandProperty] = new RecordingCommand(),
            };
            var window = new Window { Content = button };
            window.Show();

            var (service, registry) = CreateService();
            var thrown = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, button),
                Pattern = "command",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.AmbiguousCommand, rpcException.Code);
    }

    [Fact]
    public async Task Calling_Command_With_A_Slot_Selector_Should_Disambiguate()
    {
        var executed = await HeadlessFixture.Dispatch(() =>
        {
            var command = new RecordingCommand();
            var button = new TwoCommandControl
            {
                Command = command,
                [TwoCommandControl.ExtraCommandProperty] = new RecordingCommand(),
            };
            var window = new Window { Content = button };
            window.Show();

            var (service, registry) = CreateService();
            service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, button),
                Pattern = "command",
                CommandProperty = "Command",
            });

            window.Close();
            return command.Executed;
        });

        Assert.True(executed);
    }

    [Fact]
    public async Task Calling_An_Unsupported_Pattern_Should_Report_Cannot_Execute()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var textBlock = new TextBlock { Text = "hi" };
            var window = new Window { Content = textBlock };
            window.Show();

            var (service, registry) = CreateService();
            var thrown = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, textBlock),
                Pattern = "toggle",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.CannotExecute, rpcException.Code);
    }

    [Fact]
    public async Task Getting_Props_On_A_Command_Button_Should_List_The_Slot_And_Patterns()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button
            {
                Command = new RecordingCommand(),
                CommandParameter = "42",
            };
            var window = new Window { Content = button };
            window.Show();

            var registry = new NodeRegistry();
            var propertyService = new PropertyService(registry);
            var response = propertyService.GetProps(new PropsRequest { Ref = Snapshot(registry, button) });

            window.Close();
            return response;
        });

        Assert.Contains("invoke", result.Patterns);
        Assert.Contains("command", result.Patterns);
        Assert.Contains(result.CommandSlots,
            slot => slot == new CommandSlotDto("Button", "Command", "CommandParameter", true));
    }

    /// <summary>App-defined command whose CanExecute throws - inspection must survive it
    /// (the M2 SafeValueText principle applied to command slots).</summary>
    private sealed class ThrowingCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => throw new InvalidOperationException("app bug");
        public void Execute(object? parameter) => throw new InvalidOperationException("app bug");
    }

    [Fact]
    public async Task Calling_RangeValue_On_A_ProgressBar_Should_Report_Cannot_Execute()
    {
        // ProgressBarAutomationPeer advertises IRangeValueProvider but IsReadOnly=true and its
        // SetValue throws InvalidOperationException (verified on both lines) - the typed error
        // is CannotExecute, never an escaped internal error.
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var progressBar = new ProgressBar { Minimum = 0, Maximum = 100, Value = 10 };
            var window = new Window { Content = progressBar };
            window.Show();

            var (service, registry) = CreateService();
            var thrown = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, progressBar),
                Pattern = "rangeValue",
                Args = new ValueDto(ValueKind.Number, "50", null, null, false),
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.CannotExecute, rpcException.Code);
    }

    // M12 discovery: ItemsControlAutomationPeer.VerticallyScrollable/HorizontallyScrollable/
    // Scroll/SetScrollPercent (_reference/Avalonia{-11}/src/Avalonia.Controls/Automation/Peers/
    // ItemsControlAutomationPeer.cs, both lines) all read a private _scroller field that is only
    // ever populated by the class's own Scroller property - and nothing in Avalonia's source
    // calls that property. So scroll is a silent no-op for every ItemsControl-backed peer
    // (ListBox, TreeView, ComboBox's popup list, ...), regardless of whether the control is
    // actually scrollable - confirmed here by proving the real inner ScrollViewer IS scrollable
    // (Extent > Viewport) yet InvokeAction leaves its Offset untouched. A no-op that also throws
    // nothing is exactly the case the M12 plan calls a bug to fix, not pin: ActionService.Scroll
    // must report a typed cannot-execute for this case instead.
    [Fact]
    public async Task Calling_Scroll_On_A_ListBox_Should_Report_Cannot_Execute_Instead_Of_Silently_No_Opping()
    {
        var (offsetBefore, offsetAfter, thrown) = await HeadlessFixture.Dispatch(() =>
        {
            var listBox = new ListBox
            {
                Width = 100,
                Height = 100,
                ItemsSource = Enumerable.Range(0, 1000).Select(i => $"Item {i}").ToList(),
            };
            var window = new Window { Width = 200, Height = 200, Content = listBox };
            window.Show();
            for (var i = 0; i < 10; i++)
            {
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }

            var scrollViewer = (ScrollViewer)listBox.GetValue(ListBox.ScrollProperty)!;
            Assert.True(scrollViewer.Extent.Height > scrollViewer.Viewport.Height); // genuinely scrollable
            var before = scrollViewer.Offset;

            var (service, registry) = CreateService();
            var caught = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, listBox),
                Pattern = "scroll",
                ScrollVertical = 100,
            }));

            var after = scrollViewer.Offset;
            window.Close();
            return (before, after, caught);
        });

        Assert.Equal(offsetBefore, offsetAfter); // the underlying no-op, still true post-fix
        var rpcException = Assert.IsType<InspectorRpcException>(thrown);
        Assert.Equal(InspectorErrorCode.CannotExecute, rpcException.Code);
    }

    [Fact]
    public async Task Calling_Scroll_With_An_Out_Of_Range_Percent_Should_Report_Invalid_Query()
    {
        // Percent validation happens before provider lookup, so the typed error is deterministic
        // regardless of the node's scroll support (the provider itself would throw
        // ArgumentOutOfRangeException as an untyped internal error).
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "go" };
            var window = new Window { Content = button };
            window.Show();

            var (service, registry) = CreateService();
            var thrown = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, button),
                Pattern = "scroll",
                ScrollHorizontal = 150,
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.InvalidQuery, rpcException.Code);
    }

    // Both throwing-CanExecute tests bind the command to TwoCommandControl.ExtraCommand, NOT
    // Button.Command: Button itself invokes CanExecute the moment Command is assigned (to compute
    // its enabled state), so the throw would happen in the app's own code during arrange.
    [Fact]
    public async Task Calling_Scroll_On_A_Non_Scrollable_Axis_Should_Report_Cannot_Execute_Without_The_Peer_Message()
    {
        // The peer throws InvalidOperationException for a non-scrollable axis; the typed error
        // must name only the exception TYPE - app-defined peers can put arbitrary (sensitive)
        // text into exception messages, which must not cross the wire.
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var scrollViewer = new ScrollViewer
            {
                Width = 100,
                Height = 100,
                Content = new TextBlock { Text = "small" }, // fits: nothing to scroll
            };
            var window = new Window { Width = 200, Height = 200, Content = scrollViewer };
            window.Show();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var (service, registry) = CreateService();
            var thrown = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, scrollViewer),
                Pattern = "scroll",
                ScrollHorizontal = 50,
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.CannotExecute, rpcException.Code);
        Assert.Contains("InvalidOperationException", rpcException.Message);
        Assert.DoesNotContain("Operation cannot be performed", rpcException.Message);
    }

    [Fact]
    public async Task Calling_Command_With_A_Throwing_CanExecute_Should_Report_Cannot_Execute()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var control = new TwoCommandControl();
            control.SetValue(TwoCommandControl.ExtraCommandProperty, new ThrowingCommand());
            var window = new Window { Content = control };
            window.Show();

            var (service, registry) = CreateService();
            var thrown = Record.Exception(() => service.InvokeAction(new ActionRequest
            {
                Ref = Snapshot(registry, control),
                Pattern = "command",
                CommandProperty = "ExtraCommand",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.CannotExecute, rpcException.Code);
    }

    [Fact]
    public async Task Getting_Props_With_A_Throwing_CanExecute_Should_Still_List_The_Slot()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var control = new TwoCommandControl();
            control.SetValue(TwoCommandControl.ExtraCommandProperty, new ThrowingCommand());
            var window = new Window { Content = control };
            window.Show();

            var registry = new NodeRegistry();
            var propertyService = new PropertyService(registry);
            var response = propertyService.GetProps(new PropsRequest { Ref = Snapshot(registry, control) });

            window.Close();
            return response;
        });

        Assert.Contains(result.CommandSlots,
            slot => slot == new CommandSlotDto("TwoCommandControl", "ExtraCommand", null, false));
    }
}
