using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Values;

public sealed class WpfBindingDiagnosticsServiceTests
{
    [Theory]
    [InlineData(BindingStatus.Active, "active")]
    [InlineData(BindingStatus.Inactive, "inactive")]
    [InlineData(BindingStatus.Unattached, "inactive")]
    [InlineData(BindingStatus.PathError, "path-error")]
    [InlineData(BindingStatus.UpdateTargetError, "update-target-error")]
    [InlineData(BindingStatus.UpdateSourceError, "update-source-error")]
    [InlineData(BindingStatus.AsyncRequestPending, "pending")]
    [InlineData(BindingStatus.Detached, "detached")]
    public void Status_Should_Map_To_Stable_Wire_Value(BindingStatus input, string expected)
        => Assert.Equal(expected, WpfBindingDiagnosticsService.StatusText(input));

    [Fact]
    public void Unknown_Status_Should_Not_Leak_The_Framework_Enum_Value()
        => Assert.Equal("unknown", WpfBindingDiagnosticsService.StatusText((BindingStatus)int.MaxValue));

    [Fact]
    public async Task GetBindings_Should_Classify_Source_Path_And_Converter_Failures_Distinctly()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var missingSource = Bound(new Binding("Name"));
            var wrongPath = Bound(new Binding("Missing"), new Person("Ada"));
            var converterFailure = Bound(
                new Binding("Name") { Converter = new FailingConverter() },
                new Person("Ada"));
            var nodes = new WpfNodeRegistry();
            var service = new WpfBindingDiagnosticsService(nodes);
            var snapshot = nodes.BeginSnapshot();

            var results = new FrameworkElement[] { missingSource, wrongPath, converterFailure }
                .Select(node => service.GetBindings(new NodeRef(snapshot, nodes.Record(node))))
                .ToArray();

            Assert.Equal("missing-source", Assert.Single(Assert.Single(results[0].Bindings).Errors).Category);
            Assert.Equal("path-error", Assert.Single(Assert.Single(results[1].Bindings).Errors).Category);
            Assert.Equal("converter-error", Assert.Single(Assert.Single(results[2].Bindings).Errors).Category);
            Assert.Equal("error", Assert.Single(results[0].Bindings).Status);
            Assert.Equal("path-error", Assert.Single(results[1].Bindings).Status);
            Assert.Equal("error", Assert.Single(results[2].Bindings).Status);
            Assert.All(results, result => Assert.Equal("binding", Assert.Single(result.Bindings).Kind));
            Assert.All(results, result => Assert.False(result.Degraded));
            return 0;
        });
    }

    [Fact]
    public async Task GetBindings_Should_Report_DataContext_And_Template_Origins()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var person = new ExplosiveEquality();
            var child = new TextBlock();
            var parent = new Grid { DataContext = person, Children = { child } };
            var templateFactory = new FrameworkElementFactory(typeof(TextBlock));
            var button = new Button
            {
                Template = new ControlTemplate(typeof(Button)) { VisualTree = templateFactory },
                ContentTemplate = new DataTemplate(typeof(Person)),
            };
            parent.Children.Add(button);
            button.ApplyTemplate();
            var templateChild = Assert.IsType<TextBlock>(VisualTreeHelper.GetChild(button, 0));
            var styled = new TextBlock
            {
                Style = new Style(typeof(TextBlock))
                {
                    Setters = { new Setter(FrameworkElement.DataContextProperty, new Person("Styled")) },
                },
            };
            var defaulted = new TextBlock();

            var nodes = new WpfNodeRegistry();
            var service = new WpfBindingDiagnosticsService(nodes);
            var snapshot = nodes.BeginSnapshot();
            var parentResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(parent)));
            var childResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(child)));
            var buttonResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(button)));
            var templateChildResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(templateChild)));
            var styledResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(styled)));
            var defaultedResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(defaulted)));

            Assert.Equal("local", parentResult.DataContext.Origin);
            Assert.Equal("inherited", childResult.DataContext.Origin);
            Assert.NotNull(childResult.DataContext.InheritedFrom);
            Assert.Contains(buttonResult.Template.Slots, slot => slot.Slot == "control");
            Assert.Contains(buttonResult.Template.Slots, slot => slot.Slot == "content");
            Assert.NotNull(templateChildResult.Template.TemplatedParent);
            Assert.Equal("unknown", styledResult.DataContext.Origin);
            Assert.Equal("default", defaultedResult.DataContext.Origin);
            return 0;
        });
    }

    [Fact]
    public async Task Composite_Bindings_Should_Expose_Their_Child_Declarations()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var target = new TextBlock { DataContext = new Person("Ada") };
            var multi = new MultiBinding { Converter = JoinConverter.Instance };
            multi.Bindings.Add(new Binding("Name"));
            multi.Bindings.Add(new Binding("Name"));
            target.SetBinding(TextBlock.TextProperty, multi);
            var priorityTarget = new TextBlock { DataContext = new Person("Ada") };
            var priority = new PriorityBinding();
            priority.Bindings.Add(new Binding("Missing"));
            priority.Bindings.Add(new Binding("Name"));
            priorityTarget.SetBinding(TextBlock.TextProperty, priority);
            var failingTarget = new TextBlock { DataContext = new Person("Ada") };
            var failingMulti = new MultiBinding { Converter = FailingMultiConverter.Instance };
            failingMulti.Bindings.Add(new Binding("Name"));
            failingTarget.SetBinding(TextBlock.TextProperty, failingMulti);

            var nodes = new WpfNodeRegistry();
            var service = new WpfBindingDiagnosticsService(nodes);
            var snapshot = nodes.BeginSnapshot();
            var result = service.GetBindings(new NodeRef(snapshot, nodes.Record(target)));
            var priorityResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(priorityTarget)));
            var failingResult = service.GetBindings(new NodeRef(snapshot, nodes.Record(failingTarget)));

            var binding = Assert.Single(result.Bindings);
            Assert.Equal("multi-binding", binding.Kind);
            Assert.Equal(BindingMode.Default.ToString(), binding.Mode);
            Assert.Equal(typeof(JoinConverter).FullName, binding.ConverterType);
            Assert.Contains(binding.Gaps, gap => gap.Field == "bindings.path");
            Assert.Contains(binding.Gaps, gap => gap.Field == "bindings.source");
            Assert.True(result.Degraded);
            Assert.Equal(2, binding.Children.Count);
            Assert.All(binding.Children, child => Assert.Equal("binding", child.Kind));
            Assert.All(binding.Children, child => Assert.Equal("Name", child.Path));
            var priorityBinding = Assert.Single(priorityResult.Bindings);
            Assert.Equal("priority-binding", priorityBinding.Kind);
            Assert.Contains(priorityBinding.Gaps, gap => gap.Field == "bindings.mode");
            Assert.Equal(new[] { "Missing", "Name" }, priorityBinding.Children.Select(child => child.Path));
            var failingBinding = Assert.Single(failingResult.Bindings);
            Assert.Equal("converter-error", Assert.Single(failingBinding.Errors).Category);
            Assert.Equal("error", failingBinding.Status);
            return 0;
        });
    }

    [Fact]
    public async Task Unavailable_DataContext_And_Free_Form_Text_Should_Be_Explicitly_Bounded()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var nodes = new WpfNodeRegistry();
            var service = new WpfBindingDiagnosticsService(nodes);
            var snapshot = nodes.BeginSnapshot();
            var plain = new DependencyObject();

            var unsupported = service.GetBindings(new NodeRef(snapshot, nodes.Record(plain)));

            Assert.Equal("unknown", unsupported.DataContext.Origin);
            Assert.True(unsupported.Degraded);
            Assert.Contains(unsupported.Gaps, gap => gap.Field == "dataContext");

            var longPath = new string('P', 400);
            var target = Bound(new Binding(longPath), new Person("Ada"));
            var expression = BindingOperations.GetBindingExpression(target, TextBlock.TextProperty)!;
            Validation.MarkInvalid(expression, new ValidationError(
                new ExceptionValidationRule(), expression.ParentBinding,
                new string('E', 400), null));

            var diagnostic = Assert.Single(service.GetBindings(
                new NodeRef(snapshot, nodes.Record(target))).Bindings);

            Assert.Equal(BindingDiagnosticRules.MaxTextLength, diagnostic.Path!.Length);
            Assert.All(diagnostic.Errors, error =>
                Assert.InRange(error.Message.Length, 0, BindingDiagnosticRules.MaxTextLength));
            return 0;
        });
    }

    private static TextBlock Bound(Binding binding, object? dataContext = null)
    {
        var target = new TextBlock { DataContext = dataContext };
        target.SetBinding(TextBlock.TextProperty, binding);
        BindingOperations.GetBindingExpression(target, TextBlock.TextProperty)?.UpdateTarget();
        return target;
    }

    private sealed class Person(string name)
    {
        public string Name { get; set; } = name;
    }

    private sealed class ExplosiveEquality
    {
        public override bool Equals(object? obj) => throw new InvalidOperationException("Equals must not run");
        public override int GetHashCode() => 0;
    }

    private sealed class FailingConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => DependencyProperty.UnsetValue;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    private sealed class JoinConverter : IMultiValueConverter
    {
        public static JoinConverter Instance { get; } = new();

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => string.Join(" ", values);

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    private sealed class FailingMultiConverter : IMultiValueConverter
    {
        public static FailingMultiConverter Instance { get; } = new();

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => DependencyProperty.UnsetValue;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
