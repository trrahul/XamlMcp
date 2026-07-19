using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Data;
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
    public async Task Scroll_Action_Should_Complete_The_Public_Layout_Effect_Before_Returning()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var viewer = new ScrollViewer
            {
                Width = 100,
                Height = 100,
                Content = new Border { Width = 100, Height = 500 },
            };
            var tabs = new TabControl
            {
                Items =
                {
                    new TabItem
                    {
                        Header = "Data",
                        Content = new GroupBox { Header = "Scroll", Content = viewer },
                    },
                },
            };
            using var source = Host(tabs);
            Layout(tabs);
            Assert.True(viewer.ExtentHeight > viewer.ViewportHeight);
            var directPeer = UIElementAutomationPeer.CreatePeerForElement(viewer);
            var diagnosticNodes = new WpfNodeRegistry();
            var diagnosticSnapshot = diagnosticNodes.BeginSnapshot();
            _ = new WpfPropertyService(diagnosticNodes).GetProps(new PropsRequest
            {
                Ref = new NodeRef(diagnosticSnapshot, diagnosticNodes.Record(viewer)),
            });
            Assert.True(
                directPeer?.EventsSource is null,
                $"direct={directPeer?.GetType().Name}, source={directPeer?.EventsSource?.GetType().Name}");
            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();

            new WpfActionService(nodes).InvokeAction(new ActionRequest
            {
                Ref = new NodeRef(snapshotId, nodes.Record(viewer)),
                Pattern = "scroll",
                ScrollVertical = 100,
            });

            Assert.True(viewer.VerticalOffset > 0);
            return 0;
        });
    }

    [Fact]
    public async Task Forwarding_Scroll_Providers_Should_Scroll_Only_When_Their_Extent_Requires_It()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            AssertScrollableControl(CreateList(100));
            AssertNonScrollableControl(CreateList(1));
            AssertScrollableControl(CreateTree(100));
            AssertNonScrollableControl(CreateTree(1));
            AssertScrollableControl(CreateGrid(100));
            AssertNonScrollableControl(CreateGrid(1));
            AssertNonScrollableControl(new TextBox { Height = 100, Text = "short" });
            AssertNonScrollableControl(new PasswordBox { Height = 100, Password = "short" });
            AssertNonScrollableControl(new ComboBox
            {
                Height = 100,
                IsEditable = true,
                Items = { "one", "two" },
            });
            return 0;
        });
    }

    [Fact]
    public async Task Recycled_Container_Should_Require_A_Fresh_Snapshot_Before_Action()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            var items = Enumerable.Range(0, 1000)
                .Select(index => $"List item {index:0000}")
                .ToArray();
            var list = CreateList(items.Length);
            list.ItemsSource = items;
            var root = new Border { Child = list };
            using var source = Host(root);
            Layout(root);

            var registry = new WpfNodeRegistry();
            var oldSnapshotId = registry.BeginSnapshot();
            var initialContainers = Enumerable.Range(0, items.Length)
                .Select(index => list.ItemContainerGenerator.ContainerFromIndex(index))
                .OfType<ListBoxItem>()
                .Select(container => (
                    Container: container,
                    Ref: new NodeRef(oldSnapshotId, registry.Record(container))))
                .ToArray();
            Assert.NotEmpty(initialContainers);

            list.ScrollIntoView(items[^1]);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            list.UpdateLayout();

            var recycled = Assert.IsType<ListBoxItem>(
                list.ItemContainerGenerator.ContainerFromIndex(items.Length - 1));
            var oldRef = initialContainers
                .Single(pair => ReferenceEquals(pair.Container, recycled))
                .Ref;
            Assert.Equal(items[^1], recycled.Content);

            var currentSnapshotId = registry.BeginSnapshot();
            var currentRef = new NodeRef(currentSnapshotId, registry.Record(recycled));
            Assert.Equal(oldRef.NodeId, currentRef.NodeId);

            var properties = new WpfPropertyService(registry);
            AssertStale(() => properties.GetProps(new PropsRequest { Ref = oldRef }));
            var actions = new WpfActionService(registry);
            AssertStale(() => actions.InvokeAction(new ActionRequest
            {
                Ref = oldRef,
                Pattern = "select",
            }));
            Assert.Null(list.SelectedItem);

            actions.InvokeAction(new ActionRequest { Ref = currentRef, Pattern = "select" });
            Assert.Equal(items[^1], list.SelectedItem);
        });
    }

    [Fact]
    public async Task RichText_And_DocumentViewer_Should_Expose_Only_Usable_Protocol_Verbs()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            var richDocument = new FlowDocument();
            for (var index = 0; index < 40; index++)
            {
                richDocument.Blocks.Add(new Paragraph(new Run($"Rich paragraph {index}.")));
            }
            var richText = new RichTextBox { Height = 120, Document = richDocument };
            var documentViewer = new DocumentViewer
            {
                Height = 180,
                Document = CreateFixedDocument(),
            };

            var unattachedRichPatterns = DiscoverPatterns(richText);
            Assert.DoesNotContain("value", unattachedRichPatterns);
            Assert.DoesNotContain("value", DiscoverPatterns(documentViewer));

            var root = new StackPanel { Children = { richText, documentViewer } };
            using var source = Host(root);
            Layout(root);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            root.UpdateLayout();

            var richPatterns = DiscoverPatterns(richText);
            Assert.DoesNotContain("value", richPatterns);
            Assert.Contains("scroll", richPatterns);
            var viewerPatterns = DiscoverPatterns(documentViewer);
            Assert.DoesNotContain("value", viewerPatterns);
            Assert.Contains("scroll", viewerPatterns);

            var richBefore = new TextRange(
                richDocument.ContentStart,
                richDocument.ContentEnd).Text;
            var pagesBefore = documentViewer.PageCount;
            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var actions = new WpfActionService(nodes);
            NodeRef Ref(DependencyObject target)
                => new(snapshotId, nodes.Record(target));

            AssertCannot(() => actions.InvokeAction(new ActionRequest
            {
                Ref = Ref(richText),
                Pattern = "value",
                Args = StringValue("replacement"),
            }));
            AssertCannot(() => actions.InvokeAction(new ActionRequest
            {
                Ref = Ref(documentViewer),
                Pattern = "value",
                Args = StringValue("replacement"),
            }));
            Assert.Equal(richBefore, new TextRange(
                richDocument.ContentStart,
                richDocument.ContentEnd).Text);
            Assert.Equal(pagesBefore, documentViewer.PageCount);

            actions.InvokeAction(new ActionRequest
            {
                Ref = Ref(richText),
                Pattern = "scroll",
                ScrollVertical = 100,
            });
            Assert.True(richText.VerticalOffset > 0);
            actions.InvokeAction(new ActionRequest
            {
                Ref = Ref(documentViewer),
                Pattern = "scroll",
                ScrollVertical = 100,
            });
            Assert.True(documentViewer.VerticalOffset > 0 || documentViewer.MasterPageNumber > 1);
            return 0;
        });
    }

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
            var dayRef = new NodeRef(snapshotId, nodes.Record(day!));
            var actions = new WpfActionService(nodes);
            actions.InvokeAction(new ActionRequest { Ref = dayRef, Pattern = "invoke" });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            calendar.UpdateLayout();
            Assert.Equal(new DateTime(2026, 7, 20), calendar.SelectedDate);
            AssertCannot(() => actions.InvokeAction(new ActionRequest
            {
                Ref = dayRef,
                Pattern = "command",
                CommandProperty = "Command",
            }));
            Assert.Equal(new DateTime(2026, 7, 20), calendar.SelectedDate);
            return 0;
        });
    }

    [Fact]
    public async Task DataGrid_Wrappers_Should_Use_Resolvable_Public_Item_Peers()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var rows = Enumerable.Range(0, 100)
                .Select(index => new { Id = index, Name = $"Row {index}" })
                .ToArray();
            var grid = new DataGrid
            {
                Height = 180,
                AutoGenerateColumns = false,
                IsReadOnly = true,
                SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
                ItemsSource = rows,
            };
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Id",
                Binding = new Binding("Id"),
            });
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Name",
                Binding = new Binding("Name"),
            });
            using var source = Host(grid);
            Layout(grid);
            var scrollNodes = new WpfNodeRegistry();
            var scrollSnapshotId = scrollNodes.BeginSnapshot();
            new WpfActionService(scrollNodes).InvokeAction(new ActionRequest
            {
                Ref = new NodeRef(scrollSnapshotId, scrollNodes.Record(grid)),
                Pattern = "scroll",
                ScrollVertical = 100,
            });
            grid.UpdateLayout();
            var row = Assert.IsType<DataGridRow>(
                grid.ItemContainerGenerator.ContainerFromIndex(99));
            var cell = Assert.IsType<DataGridCell>(FindVisual<DataGridCell>(row, _ => true));

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var properties = new WpfPropertyService(nodes);
            NodeRef Ref(DependencyObject target)
                => new(snapshotId, nodes.Record(target));
            string[] Patterns(DependencyObject target)
                => properties.GetProps(new PropsRequest { Ref = Ref(target) }).Patterns.ToArray();

            Assert.Contains("select", Patterns(row));
            var cellPatterns = Patterns(cell);
            Assert.DoesNotContain("invoke", cellPatterns);
            Assert.Contains("value", cellPatterns);
            Assert.Contains("select", cellPatterns);
            var actions = new WpfActionService(nodes);
            AssertCannot(() => actions.InvokeAction(new ActionRequest
            {
                Ref = Ref(cell),
                Pattern = "value",
                Args = StringValue("replacement"),
            }));
            Assert.Equal("Row 99", rows[99].Name);
            actions.InvokeAction(new ActionRequest { Ref = Ref(cell), Pattern = "select" });
            Assert.True(cell.IsSelected);
            actions.InvokeAction(new ActionRequest { Ref = Ref(row), Pattern = "select" });
            Assert.True(row.IsSelected);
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
            var menuItem = new MenuItem { Header = "Disabled", IsEnabled = false };
            var combo = new ComboBox { Items = { "Fixed" }, SelectedIndex = 0 };
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            var root = new StackPanel { Children = { text, progress, button, menuItem, combo } };
            using var source = Host(root);
            Layout(root);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var service = new WpfActionService(nodes);
            var textRef = new NodeRef(snapshotId, nodes.Record(text));
            var progressRef = new NodeRef(snapshotId, nodes.Record(progress));
            var buttonRef = new NodeRef(snapshotId, nodes.Record(button));
            var menuRef = new NodeRef(snapshotId, nodes.Record(menuItem));
            var comboRef = new NodeRef(snapshotId, nodes.Record(combo));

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
            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = menuRef,
                Pattern = "invoke",
            }));
            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = comboRef,
                Pattern = "value",
                Args = StringValue("replacement"),
            }));

            Assert.Equal("fixed", text.Text);
            Assert.Equal(25, progress.Value);
            Assert.Equal(0, clicks);
            Assert.Equal("Fixed", combo.SelectedItem);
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

    private static ListBox CreateList(int count)
    {
        var list = new ListBox
        {
            Height = 100,
            ItemsSource = Enumerable.Range(0, count).Select(index => $"Item {index}").ToArray(),
        };
        ScrollViewer.SetCanContentScroll(list, true);
        VirtualizingPanel.SetIsVirtualizing(list, true);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        return list;
    }

    private static TreeView CreateTree(int childCount)
    {
        var root = new TreeViewItem { Header = "Root", IsExpanded = true };
        for (var index = 0; index < childCount; index++)
        {
            root.Items.Add(new TreeViewItem { Header = $"Child {index}" });
        }
        return new TreeView { Height = 100, Items = { root } };
    }

    private static DataGrid CreateGrid(int count)
        => new()
        {
            Height = 100,
            ItemsSource = Enumerable.Range(0, count)
                .Select(index => new { Id = index, Name = $"Row {index}" })
                .ToArray(),
        };

    private static FixedDocument CreateFixedDocument()
    {
        var document = new FixedDocument();
        for (var index = 1; index <= 2; index++)
        {
            var page = new FixedPage { Width = 600, Height = 800 };
            var label = new TextBlock
            {
                FontSize = 36,
                Text = $"Document page {index}",
            };
            FixedPage.SetLeft(label, 60);
            FixedPage.SetTop(label, 60);
            page.Children.Add(label);
            document.Pages.Add(new PageContent { Child = page });
        }
        return document;
    }

    private static string[] DiscoverPatterns(DependencyObject target)
    {
        var nodes = new WpfNodeRegistry();
        var snapshotId = nodes.BeginSnapshot();
        return new WpfPropertyService(nodes).GetProps(new PropsRequest
        {
            Ref = new NodeRef(snapshotId, nodes.Record(target)),
        }).Patterns.ToArray();
    }

    private static void AssertScrollableControl(Control control)
    {
        var root = new Border { Child = control };
        using var source = Host(root);
        Layout(root);
        var viewer = Assert.IsType<ScrollViewer>(FindVisual<ScrollViewer>(control, _ => true));
        Assert.True(viewer.ExtentHeight > viewer.ViewportHeight);

        var nodes = new WpfNodeRegistry();
        var snapshotId = nodes.BeginSnapshot();
        var nodeRef = new NodeRef(snapshotId, nodes.Record(control));
        Assert.Contains("scroll", new WpfPropertyService(nodes)
            .GetProps(new PropsRequest { Ref = nodeRef }).Patterns);

        new WpfActionService(nodes).InvokeAction(new ActionRequest
        {
            Ref = nodeRef,
            Pattern = "scroll",
            ScrollVertical = 100,
        });
        Assert.True(viewer.VerticalOffset > 0);
    }

    private static void AssertNonScrollableControl(Control control)
    {
        var root = new Border { Child = control };
        using var source = Host(root);
        Layout(root);
        var viewer = Assert.IsType<ScrollViewer>(FindVisual<ScrollViewer>(control, _ => true));
        Assert.True(viewer.ExtentHeight <= viewer.ViewportHeight);

        var nodes = new WpfNodeRegistry();
        var snapshotId = nodes.BeginSnapshot();
        var nodeRef = new NodeRef(snapshotId, nodes.Record(control));
        Assert.Contains("scroll", new WpfPropertyService(nodes)
            .GetProps(new PropsRequest { Ref = nodeRef }).Patterns);
        AssertCannot(() => new WpfActionService(nodes).InvokeAction(new ActionRequest
        {
            Ref = nodeRef,
            Pattern = "scroll",
            ScrollVertical = 100,
        }));
        Assert.Equal(0, viewer.VerticalOffset);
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

    private static void AssertStale(Action action)
        => Assert.Equal(
            InspectorErrorCode.StaleSnapshot,
            Assert.Throws<XamlMcp.Protocol.JsonRpc.InspectorRpcException>(action).Code);
}
