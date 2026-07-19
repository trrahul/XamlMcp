using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Interaction;

public sealed class WpfControlPatternMatrixTests
{
    [Fact]
    public async Task Selection_Provider_State_Rules_Should_Be_Typed_And_Mutate_Containers()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var red = new ListBoxItem { Content = "Red" };
            var blue = new ListBoxItem { Content = "Blue" };
            var list = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                Items = { red, blue },
            };
            var apple = new ComboBoxItem { Content = "Apple" };
            var banana = new ComboBoxItem { Content = "Banana" };
            var combo = new ComboBox { Items = { apple, banana }, SelectedItem = apple };
            var leaf = new TreeViewItem { Header = "Leaf" };
            var tree = new TreeView { Items = { leaf } };
            var root = new StackPanel { Children = { list, combo, tree } };
            using var source = Host(root);
            Layout(root);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var service = new WpfActionService(nodes);
            NodeRef Ref(DependencyObject target) => new(snapshotId, nodes.Record(target));
            void Action(DependencyObject target, string pattern) => service.InvokeAction(
                new ActionRequest { Ref = Ref(target), Pattern = pattern });

            Action(red, "select");
            Action(blue, "addToSelection");
            Assert.True(red.IsSelected);
            Assert.True(blue.IsSelected);
            Assert.Equal(2, list.SelectedItems.Count);
            Action(red, "removeFromSelection");
            Assert.False(red.IsSelected);
            Assert.True(blue.IsSelected);
            Assert.Single(list.SelectedItems);

            AssertCannot(() => Action(banana, "addToSelection"));
            Assert.Same(apple, combo.SelectedItem);
            Assert.False(banana.IsSelected);

            var leafPatterns = new WpfPropertyService(nodes).GetProps(
                new PropsRequest { Ref = Ref(leaf) }).Patterns;
            Assert.Contains("expand", leafPatterns);
            Assert.Contains("collapse", leafPatterns);
            AssertCannot(() => Action(leaf, "expand"));
            Assert.False(leaf.IsExpanded);
            return 0;
        });
    }

    [Fact]
    public async Task Selector_And_Calendar_Wrappers_Should_Use_Their_Public_Item_Peers()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            var tabItem = new TabItem { Header = "Tab" };
            var tabs = new TabControl { Items = { tabItem } };
            var listItem = new ListBoxItem { Content = "List item" };
            var list = new ListBox { SelectionMode = SelectionMode.Multiple, Items = { listItem } };
            var comboItem = new ComboBoxItem { Content = "Combo item" };
            var combo = new ComboBox { Items = { comboItem } };
            var treeItem = new TreeViewItem { Header = "Tree", Items = { "Leaf" } };
            var tree = new TreeView { Items = { treeItem } };
            var calendar = new Calendar
            {
                DisplayDate = new DateTime(2026, 7, 19),
                SelectedDate = new DateTime(2026, 7, 19),
            };
            var root = new StackPanel
            {
                Children = { tabs, list, combo, tree, calendar },
            };
            using var source = Host(root);
            Layout(root);
            combo.IsDropDownOpen = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            combo.UpdateLayout();
            var day = FindVisual<CalendarDayButton>(root, button =>
                button.DataContext is DateTime date && date == new DateTime(2026, 7, 20));
            Assert.NotNull(day);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var properties = new WpfPropertyService(nodes);
            string[] Patterns(DependencyObject target)
                => properties.GetProps(new PropsRequest
                {
                    Ref = new NodeRef(snapshotId, nodes.Record(target)),
                }).Patterns.ToArray();

            Assert.Equal(["select", "addToSelection", "removeFromSelection"], Patterns(tabItem));
            Assert.Equal(["select", "addToSelection", "removeFromSelection"], Patterns(listItem));
            Assert.Equal(["select", "addToSelection", "removeFromSelection"], Patterns(comboItem));
            Assert.Equal(
                ["expand", "collapse", "select", "addToSelection", "removeFromSelection"],
                Patterns(treeItem));
            Assert.Equal(
                ["invoke", "select", "addToSelection", "removeFromSelection", "command"],
                Patterns(day!));
            return 0;
        });
    }

    [Fact]
    public async Task Inbox_Control_Peers_Should_Advertise_The_Protocol_Vocabulary_They_Expose()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var controls = new (UIElement Control, string[] Expected)[]
            {
                (new Button { Content = "Button" }, ["invoke", "command"]),
                (new RepeatButton { Content = "Repeat" }, ["invoke", "command"]),
                (new ToggleButton { Content = "Toggle" }, ["toggle", "command"]),
                (new CheckBox { Content = "Check" }, ["toggle", "command"]),
                (new RadioButton { Content = "Radio" },
                    ["select", "addToSelection", "removeFromSelection", "command"]),
                (new TextBox(), ["value", "scroll"]),
                (new PasswordBox(), ["value", "scroll"]),
                (new ComboBox { IsEditable = true }, ["value", "expand", "collapse", "scroll"]),
                (new DatePicker(), ["value", "expand", "collapse"]),
                (new Slider(), ["rangeValue"]),
                (new ScrollBar(), ["rangeValue"]),
                (new ProgressBar(), ["rangeValue"]),
                (new TextBlock { Text = "Static" }, []),
                (new Label { Content = "Static" }, []),
                (new Border(), []),
            };
            var root = new StackPanel();
            foreach (var (control, _) in controls) root.Children.Add(control);
            using var source = Host(root);
            Layout(root);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var properties = new WpfPropertyService(nodes);
            foreach (var (control, expected) in controls)
            {
                var nodeRef = new NodeRef(snapshotId, nodes.Record(control));
                var actual = properties.GetProps(new PropsRequest { Ref = nodeRef }).Patterns;
                Assert.True(
                    expected.SequenceEqual(actual, StringComparer.Ordinal),
                    $"{control.GetType().Name}: expected [{string.Join(", ", expected)}], " +
                    $"actual [{string.Join(", ", actual)}]");
            }
            return 0;
        });
    }

    [Fact]
    public async Task ReadOnly_And_Disabled_Providers_Should_Return_CannotExecute_Without_Mutation()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var text = new TextBox { Text = "fixed", IsReadOnly = true };
            var progress = new ProgressBar { Minimum = 0, Maximum = 100, Value = 25 };
            var button = new Button { Content = "Disabled", IsEnabled = false };
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            var root = new StackPanel { Children = { text, progress, button } };
            using var source = Host(root);
            Layout(root);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var service = new WpfActionService(nodes);
            var textRef = new NodeRef(snapshotId, nodes.Record(text));
            var progressRef = new NodeRef(snapshotId, nodes.Record(progress));
            var buttonRef = new NodeRef(snapshotId, nodes.Record(button));

            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = textRef,
                Pattern = "value",
                Args = StringValue("changed"),
            }));
            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = progressRef,
                Pattern = "rangeValue",
                Args = StringValue("60"),
            }));
            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = buttonRef,
                Pattern = "invoke",
            }));

            Assert.Equal("fixed", text.Text);
            Assert.Equal(25, progress.Value);
            Assert.Equal(0, clicks);
            return 0;
        });
    }

    [Fact]
    public async Task Hyperlink_Should_Advertise_And_Invoke_Its_Public_ContentElement_Provider()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var invoked = false;
            var hyperlink = new Hyperlink(new Run("Invoke"));
            hyperlink.Click += (_, _) => invoked = true;
            var text = new TextBlock();
            text.Inlines.Add(hyperlink);
            using var source = Host(text);
            Layout(text);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var nodeRef = new NodeRef(snapshotId, nodes.Record(hyperlink));
            var props = new WpfPropertyService(nodes).GetProps(new PropsRequest { Ref = nodeRef });

            Assert.Contains("invoke", props.Patterns);
            new WpfActionService(nodes).InvokeAction(new ActionRequest
            {
                Ref = nodeRef,
                Pattern = "invoke",
            });
            Assert.True(invoked);
            return 0;
        });
    }

    private static HwndSource Host(FrameworkElement root)
        => new(new HwndSourceParameters("m16-pattern-host")
        {
            Width = 800,
            Height = 600,
            WindowStyle = 0,
        })
        {
            RootVisual = root,
        };

    private static void Layout(FrameworkElement root)
    {
        root.Measure(new Size(800, 600));
        root.Arrange(new Rect(0, 0, 800, 600));
        root.UpdateLayout();
    }

    private static T? FindVisual<T>(DependencyObject root, Func<T, bool> predicate)
        where T : DependencyObject
    {
        if (root is T match && predicate(match)) return match;
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var result = FindVisual(VisualTreeHelper.GetChild(root, index), predicate);
            if (result is not null) return result;
        }
        return null;
    }

    private static ValueDto StringValue(string value)
        => new(ValueKind.String, value, nameof(String), value, false);

    private static void AssertCannot(Action action)
        => Assert.Equal(
            InspectorErrorCode.CannotExecute,
            Assert.Throws<XamlMcp.Protocol.JsonRpc.InspectorRpcException>(action).Code);
}
