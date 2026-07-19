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

/// <summary>In-proc pins of each control's advertised props.Patterns set, run on both Avalonia
/// lines so a 12.x automation-peer regression fails the 12.1.0 leg (the live matrix only covers 11.3.18).</summary>
public class ControlPatternMatrixTests
{
    private static bool IsAvalonia12 => HeadlessFixture.LoadedAvaloniaVersion.Major >= 12;

    // Pinned via source reading of _reference/Avalonia{-11}/src/Avalonia.Controls/Automation/Peers
    // (ground truth per CLAUDE.md: GetProviderCore does a bare type-assignability check) and
    // confirmed by running this test on both AvaloniaTestVersion legs. One agent-side exception
    // to "the peer CLASS implements the interface is the whole story": scroll is advertised only
    // when the RESOLVED IScrollProvider is not ItemsControlAutomationPeer itself, whose provider
    // is permanently dead (its _scroller field is never populated upstream, both lines) - the A2
    // round trip forbids advertising a verb dispatch always rejects.
    //
    // "command" is intentionally excluded from every set (see BuildControls): Button/MenuItem/etc.
    // register a static ICommand-typed AvaloniaProperty regardless of whether a command is bound,
    // so CommandSlots.Discover always finds a slot and PropertyService always appends "command" -
    // pinning it here would just restate "this type has a Command property", not a peer fact.
    private static readonly Dictionary<string, string[]> ExpectedPatterns = new()
    {
        ["Button"] = ["invoke"],
        ["CheckBox"] = ["toggle"],
        ["CheckBox(ThreeState)"] = ["toggle"],
        ["ToggleSwitch"] = ["toggle"],
        ["RadioButton"] = ["toggle", "select", "addToSelection", "removeFromSelection"],
        ["TextBox"] = ["value"],
        ["Slider"] = ["rangeValue"],
        // NumericUpDownAutomationPeer (IRangeValueProvider) exists only on the 12.x line
        // (_reference/Avalonia/.../NumericUpDownAutomationPeer.cs, added after 11.3.18); on
        // 11.3.18 Control.OnCreateAutomationPeer falls back to NoneAutomationPeer (no providers).
        ["NumericUpDown"] = IsAvalonia12 ? ["rangeValue"] : [],
        ["ComboBox"] = ["value", "expand", "collapse"],
        ["ComboBoxItem"] = ["select", "addToSelection", "removeFromSelection"],
        ["ListBox"] = [],
        ["ListBoxItem"] = ["select", "addToSelection", "removeFromSelection"],
        ["TabControl"] = [],
        ["TabItem"] = ["select", "addToSelection", "removeFromSelection"],
        ["TreeView"] = [],
        // TreeViewItemAutomationPeer gains ISelectionItemProvider only on the 12.x line
        // (_reference/Avalonia/.../TreeViewItemAutomationPeer.cs); 11.3.18's peer is
        // ItemsControlAutomationPeer (dead scroll, so nothing advertised; no
        // IExpandCollapseProvider on either line - see the
        // Calling_Expand_On_A_TreeViewItem_Should_Report_Cannot_Execute smoke below).
        ["TreeViewItem"] = IsAvalonia12 ? ["select", "addToSelection", "removeFromSelection"] : [],
        ["Expander"] = ["expand", "collapse"],
        ["Menu"] = [],
        // MenuItemAutomationPeer.GetProviderCore excludes IToggleProvider whenever
        // ToggleType == MenuItemToggleType.None (the default for a plain MenuItem), on both
        // lines - so an un-toggled MenuItem advertises nothing.
        ["MenuItem"] = [],
        ["ScrollViewer"] = ["scroll"],
        ["DatePicker"] = ["value"],
        ["TimePicker"] = ["value"],
        // AutoCompleteBoxAutomationPeer (IExpandCollapseProvider, IValueProvider) exists only on
        // the 12.x line (_reference/Avalonia/.../AutoCompleteBoxAutomationPeer.cs); 11.3.18 has no
        // override so it falls back to NoneAutomationPeer (no providers).
        ["AutoCompleteBox"] = IsAvalonia12 ? ["expand", "collapse", "value"] : [],
    };

    // Builds one instance of every control from the matrix, wiring items to their parents (a
    // ComboBoxItem inside its ComboBox, a ListBoxItem inside its ListBox, etc.) so the parented
    // peers materialize with the same shape a real app would produce.
    private static List<(string Name, Control Control)> BuildControls(Window window)
    {
        var comboItem1 = new ComboBoxItem { Content = "Apple" };
        var comboItem2 = new ComboBoxItem { Content = "Banana" };
        var comboBox = new ComboBox { Items = { comboItem1, comboItem2 } };

        var listBoxItem = new ListBoxItem { Content = "Item" };
        var listBox = new ListBox { Items = { listBoxItem } };

        var tabItem = new TabItem { Header = "Tab", Content = new TextBlock { Text = "content" } };
        var tabControl = new TabControl { Items = { tabItem } };

        var treeViewItem = new TreeViewItem { Header = "Node" };
        var treeView = new TreeView { Items = { treeViewItem } };

        var menuItem = new MenuItem { Header = "File" };
        var menu = new Menu { Items = { menuItem } };

        var expander = new Expander { Header = "h", Content = new TextBlock { Text = "c" } };

        var scrollViewer = new ScrollViewer
        {
            Height = 100,
            Content = new StackPanel
            {
                Children = { new Border { Height = 2000 }, new TextBlock { Text = "tail" } },
            },
        };

        var controls = new List<(string Name, Control Control)>
        {
            ("Button", new Button { Content = "b" }),
            ("CheckBox", new CheckBox()),
            ("CheckBox(ThreeState)", new CheckBox { IsThreeState = true }),
            ("ToggleSwitch", new ToggleSwitch()),
            ("RadioButton", new RadioButton()),
            ("TextBox", new TextBox()),
            ("Slider", new Slider { Minimum = 0, Maximum = 100 }),
            ("NumericUpDown", new NumericUpDown { Minimum = 0, Maximum = 10 }),
            ("ComboBox", comboBox),
            ("ComboBoxItem", comboItem1),
            ("ListBox", listBox),
            ("ListBoxItem", listBoxItem),
            ("TabControl", tabControl),
            ("TabItem", tabItem),
            ("TreeView", treeView),
            ("TreeViewItem", treeViewItem),
            ("Expander", expander),
            ("Menu", menu),
            ("MenuItem", menuItem),
            ("ScrollViewer", scrollViewer),
            ("DatePicker", new DatePicker()),
            ("TimePicker", new TimePicker()),
            ("AutoCompleteBox", new AutoCompleteBox()),
        };

        var root = new StackPanel();
        foreach (var (_, control) in controls)
        {
            // Items already hang off their container via the Items collections above; adding them
            // again here would double-parent.
            if (control is ComboBoxItem or ListBoxItem or TabItem or TreeViewItem or MenuItem)
            {
                continue;
            }

            root.Children.Add(control);
        }

        window.Content = root;
        return controls;
    }

    [Fact]
    public async Task Getting_Props_Should_Advertise_The_Pinned_Pattern_Set_Per_Control()
    {
        var mismatches = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window();
            var controls = BuildControls(window);
            window.Show();

            var registry = new NodeRegistry();
            var properties = new PropertyService(registry);
            var diffs = new List<string>();

            foreach (var (name, control) in controls)
            {
                var snapshotId = registry.BeginSnapshot();
                var props = properties.GetProps(new PropsRequest
                {
                    Ref = new NodeRef(snapshotId, registry.Record(control)),
                });

                var actual = props.Patterns
                    .Where(pattern => pattern != "command")
                    .OrderBy(pattern => pattern, StringComparer.Ordinal)
                    .ToArray();
                var expected = ExpectedPatterns[name]
                    .OrderBy(pattern => pattern, StringComparer.Ordinal)
                    .ToArray();

                if (!actual.SequenceEqual(expected))
                {
                    diffs.Add($"{name}: expected [{string.Join(",", expected)}] but got [{string.Join(",", actual)}]");
                }
            }

            window.Close();
            return diffs;
        });

        Assert.Empty(mismatches);
    }

    [Fact]
    public async Task Calling_Select_On_A_ListBoxItem_Should_Update_ListBox_SelectedIndex()
    {
        var selectedIndex = await HeadlessFixture.Dispatch(() =>
        {
            var item0 = new ListBoxItem { Content = "Zero" };
            var item1 = new ListBoxItem { Content = "One" };
            var listBox = new ListBox { Items = { item0, item1 } };
            var window = new Window { Content = listBox };
            window.Show();

            var registry = new NodeRegistry();
            var actions = new ActionService(registry);
            var snapshotId = registry.BeginSnapshot();
            actions.InvokeAction(new ActionRequest
            {
                Ref = new NodeRef(snapshotId, registry.Record(item1)),
                Pattern = "select",
            });

            var index = listBox.SelectedIndex;
            window.Close();
            return index;
        });

        Assert.Equal(1, selectedIndex);
    }

    [Fact]
    public async Task Calling_Expand_On_A_TreeViewItem_Should_Report_Cannot_Execute()
    {
        // Discover-and-pin (docs/plans/M12-control-matrix.md Global Constraints): the plan expects
        // expand to flip IsExpanded, but TreeViewItemAutomationPeer never implements
        // IExpandCollapseProvider on either line (verified against
        // _reference/Avalonia{-11}/src/Avalonia.Controls/Automation/Peers/TreeViewItemAutomationPeer.cs) -
        // IsExpanded has no action-pattern hook at all. Recorded in the findings doc.
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var child = new TreeViewItem { Header = "Child" };
            var parentItem = new TreeViewItem { Header = "Parent", Items = { child } };
            var treeView = new TreeView { Items = { parentItem } };
            var window = new Window { Content = treeView };
            window.Show();

            var registry = new NodeRegistry();
            var actions = new ActionService(registry);
            var snapshotId = registry.BeginSnapshot();
            var thrown = Record.Exception(() => actions.InvokeAction(new ActionRequest
            {
                Ref = new NodeRef(snapshotId, registry.Record(parentItem)),
                Pattern = "expand",
            }));

            window.Close();
            return thrown;
        });

        var rpcException = Assert.IsType<InspectorRpcException>(exception);
        Assert.Equal(InspectorErrorCode.CannotExecute, rpcException.Code);
    }

    [Fact]
    public async Task Calling_RangeValue_On_A_Slider_Should_Set_Value()
    {
        var value = await HeadlessFixture.Dispatch(() =>
        {
            var slider = new Slider { Minimum = 0, Maximum = 100, Value = 25 };
            var window = new Window { Content = slider };
            window.Show();

            var registry = new NodeRegistry();
            var actions = new ActionService(registry);
            var snapshotId = registry.BeginSnapshot();
            actions.InvokeAction(new ActionRequest
            {
                Ref = new NodeRef(snapshotId, registry.Record(slider)),
                Pattern = "rangeValue",
                Args = new ValueDto(ValueKind.String, "60", null, null, false),
            });

            var result = slider.Value;
            window.Close();
            return result;
        });

        Assert.Equal(60, value);
    }

    [Fact]
    public async Task Calling_Toggle_On_A_CheckBox_Should_Flip_IsChecked()
    {
        var isChecked = await HeadlessFixture.Dispatch(() =>
        {
            var checkBox = new CheckBox { IsChecked = false };
            var window = new Window { Content = checkBox };
            window.Show();

            var registry = new NodeRegistry();
            var actions = new ActionService(registry);
            var snapshotId = registry.BeginSnapshot();
            actions.InvokeAction(new ActionRequest
            {
                Ref = new NodeRef(snapshotId, registry.Record(checkBox)),
                Pattern = "toggle",
            });

            var value = checkBox.IsChecked;
            window.Close();
            return value;
        });

        Assert.True(isChecked);
    }
}
