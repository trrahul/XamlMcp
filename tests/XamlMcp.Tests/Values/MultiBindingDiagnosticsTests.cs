using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml.MarkupExtensions;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public sealed class MultiBindingDiagnosticsTests
{
    [Fact]
    public async Task Children_Should_Preserve_Order_Sources_And_Captured_Values_Without_Reevaluation()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var first = new NameSource("Ada");
            var last = new NameSource("Lovelace");
            var converter = new JoiningConverter();
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = converter,
                Bindings = { From(first), From(last) },
            });
            Assert.Equal("Ada Lovelace", target.Text);
            var reads = (first.Reads, last.Reads, converter.Calls);

            var result = Inspect(target);
            var parent = Assert.Single(result.Bindings);

            Assert.Equal(reads, (first.Reads, last.Reads, converter.Calls));
            AssertCompositeGaps(result);
            Assert.Equal("multi-binding", parent.Kind);
            Assert.Equal(BindingModeTests.ExpectedMultiBindingMode, parent.Mode);
            Assert.Equal(typeof(JoiningConverter).FullName, parent.ConverterType);
            Assert.Equal("Ada Lovelace", parent.CurrentValue.Text);
            Assert.Null(parent.Path);
            Assert.Null(parent.Source);
            Assert.Null(parent.SourceType);
            Assert.Equal(new[] { "Ada", "Lovelace" }, parent.Children.Select(child => child.CurrentValue.Text));
            Assert.All(parent.Children, child =>
            {
                Assert.Equal("binding", child.Kind);
                Assert.Equal("Text", child.TargetProperty);
                Assert.Equal("Name", child.Path);
                Assert.Equal(typeof(NameSource).FullName, child.SourceType);
                Assert.Equal(nameof(NameSource), child.Source!.Summary);
                Assert.Null(child.Source.Text);
                Assert.Equal("OneWay", child.Mode);
                Assert.Equal("active", child.Status);
                Assert.Empty(child.Gaps);
                Assert.Empty(child.Errors);
            });
            return true;
        });
    }

    [Fact]
    public async Task Nested_MultiBindings_Should_Report_Each_Level_And_Its_Own_Value()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = new JoiningConverter(),
                Bindings =
                {
                    new MultiBinding
                    {
                        Converter = new JoiningConverter(),
                        Bindings = { From(new NameSource("Ada")), From(new NameSource("Lovelace")) },
                    },
                    From(new NameSource("III")),
                },
            });

            var result = Inspect(target);
            var parent = Assert.Single(result.Bindings);
            AssertCompositeGaps(result);
            Assert.Equal("Ada Lovelace III", parent.CurrentValue.Text);
            Assert.Equal(2, parent.Children.Count);
            var nested = parent.Children[0];
            Assert.Equal("multi-binding", nested.Kind);
            Assert.Equal(BindingModeTests.ExpectedMultiBindingMode, nested.Mode);
            Assert.Equal("Ada Lovelace", nested.CurrentValue.Text);
            Assert.Null(nested.Path);
            Assert.Null(nested.Source);
            Assert.Equal(new[] { "Ada", "Lovelace" }, nested.Children.Select(child => child.CurrentValue.Text));
            Assert.Equal("III", parent.Children[1].CurrentValue.Text);
            Assert.All(Flatten(parent), row => Assert.Equal("Text", row.TargetProperty));
            return true;
        });
    }

    [Fact]
    public async Task Child_Inspection_Should_Not_Format_Records_Or_Collection_Items()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var item = new NameSource("Ada");
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = new JoiningConverter(),
                Bindings = { new Binding { Source = item }, new Binding { Source = new[] { item } } },
            });
            var reads = item.Reads;

            var children = Assert.Single(Inspect(target).Bindings).Children;

            Assert.Equal(reads, item.Reads);
            Assert.Equal(nameof(NameSource), children[0].CurrentValue.Summary);
            Assert.Null(children[0].CurrentValue.Text);
            Assert.Equal(ValueKind.Collection, children[1].CurrentValue.Kind);
            Assert.Equal(typeof(NameSource[]).Name, children[1].CurrentValue.Summary);
            return true;
        });
    }

    [Fact]
    public async Task Child_Inspection_Should_Not_Consume_Deferred_Sources_Or_Values()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            using var queue = new System.Collections.Concurrent.BlockingCollection<int> { 1, 2, 3 };
            queue.CompleteAdding();
            var sequence = queue.GetConsumingEnumerable();
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = new JoiningConverter(),
                Bindings = { new Binding { Source = sequence }, new Binding("Count") { Source = queue }, From(new NameSource("Ada")) },
            });
            Assert.Equal("Ada", target.Text);
            Assert.Equal(3, queue.Count);

            var children = Assert.Single(Inspect(target).Bindings).Children;

            Assert.Equal(3, queue.Count);
            Assert.Equal(ValueKind.Collection, children[0].CurrentValue.Kind);
            Assert.Equal(sequence.GetType().Name, children[0].CurrentValue.Summary);
            Assert.Equal(queue.GetType().Name, children[1].Source!.Summary);
            return true;
        });
    }

    [Fact]
    public async Task Compiled_Children_Should_Expose_Their_Own_Value_And_Mode()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = new JoiningConverter(),
                Bindings =
                {
                    new CompiledBindingExtension { Source = "Ada", Mode = BindingMode.OneTime },
                    From(new NameSource("Lovelace")),
                },
            });

            var parent = Assert.Single(Inspect(target).Bindings);
            Assert.Equal(2, parent.Children.Count);
            Assert.Equal("Ada", parent.Children[0].CurrentValue.Text);
            Assert.Equal("OneTime", parent.Children[0].Mode);
            Assert.Equal("Lovelace", parent.Children[1].CurrentValue.Text);
            return true;
        });
    }

    [Fact]
    public async Task Child_Converter_Returning_UnsetValue_Should_Not_Report_A_Failure()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = new JoiningConverter { PropagateUnset = true },
                Bindings = { new Binding("Name") { Source = new NameSource("Ada"), Converter = new UnsetConverter() } },
            });

            var parent = Assert.Single(Inspect(target).Bindings);
            var child = Assert.Single(parent.Children);
            Assert.Empty(parent.Errors);
            Assert.Empty(child.Errors);
            Assert.Equal("active", child.Status);
            Assert.DoesNotContain(child.Gaps, gap => gap.Field == "bindings.errors.raw");
            return true;
        });
    }

    [Fact]
    public async Task Child_Failures_Should_Expose_Their_Retained_Exception_Data_And_Survive_Json()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var source = new NameSource("Ada");
            var converter = new FailingConverter();
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = new JoiningConverter { PropagateUnset = true },
                Bindings =
                {
                    new Binding("Missing") { Source = source },
                    new Binding("Name") { Source = source, Converter = converter },
                },
            });
            var calls = converter.Calls;

            var result = Inspect(target);
            var parent = Assert.Single(result.Bindings);
            Assert.Equal(calls, converter.Calls);
            Assert.Empty(parent.Errors);
            Assert.Equal("path-error", Assert.Single(parent.Children[0].Errors).Category);
            Assert.NotNull(Assert.Single(parent.Children[0].Errors).Exception);
            var error = Assert.Single(parent.Children[1].Errors);
            Assert.Equal("converter-error", error.Category);
            var retained = Assert.Single(Flatten(error.Exception!), exception => exception.Message == "child converter failed");
            Assert.Equal("Ada", Assert.Single(retained.Data!.Entries, entry => entry.Key.Value == "Input").Value.Value);
            Assert.DoesNotContain(result.Gaps, gap => gap.Field == "bindings.errors.raw");

            var copy = JsonSerializer.Deserialize<BindingsResult>(
                JsonSerializer.Serialize(result, InspectorJson.Options), InspectorJson.Options)!;
            var copiedError = Assert.Single(Assert.Single(copy.Bindings).Children[1].Errors);
            var copiedRetained = Assert.Single(Flatten(copiedError.Exception!), exception => exception.Message == "child converter failed");
            Assert.Equal("Ada", Assert.Single(copiedRetained.Data!.Entries, entry => entry.Key.Value == "Input").Value.Value);
            return true;
        });
    }

    [Fact]
    public async Task Reading_A_Disposed_Composite_Should_Not_Restart_Its_Children()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var source = new NameSource("Ada");
            var converter = new JoiningConverter();
            var target = new TextBlock();
            var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = converter,
                Bindings = { From(source), From(source) },
            });
            var expression = BindingOperations.GetBindingExpressionBase(target, TextBlock.TextProperty)!;
            attachment.Dispose();
            var reads = (source.Reads, converter.Calls);

            var info = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require()(expression);

            Assert.False(info.IsRunning);
            Assert.NotNull(info.ChildExpressions);
            Assert.Equal(2, info.ChildExpressions.Count);
            Assert.All(info.ChildExpressions, child => Assert.Null(child));
            Assert.Equal(reads, (source.Reads, converter.Calls));
            Assert.Null(BindingOperations.GetBindingExpressionBase(target, TextBlock.TextProperty));
            return true;
        });
    }

    [Fact]
    public async Task Unavailable_Children_Should_Degrade_Only_Child_Inspection()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, ManyChildren(2));
            var normal = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require();
            var unavailable = Reader(expression => normal(expression) with { ChildExpressions = null });

            var result = Inspect(target, unavailable);
            var parent = Assert.Single(result.Bindings);

            Assert.True(result.Degraded);
            Assert.Empty(parent.Children);
            Assert.Equal(BindingModeTests.ExpectedMultiBindingMode, parent.Mode);
            Assert.Equal("Ada", parent.CurrentValue.Text);
            Assert.NotNull(parent.ConverterType);
            AssertCompositeGaps(result, "bindings.children");
            Assert.Contains(parent.Gaps, gap => gap.Field == "bindings.children");
            return true;
        });
    }

    [Fact]
    public async Task Missing_Child_Slots_Should_Preserve_Subsequent_Child_Indexes()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, new MultiBinding
            {
                Converter = new JoiningConverter(),
                Bindings = { From(new NameSource("Ada")), From(new NameSource("Grace")) },
            });
            var parentExpression = BindingOperations.GetBindingExpressionBase(target, TextBlock.TextProperty)!;
            var normal = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require();
            var children = normal(parentExpression).ChildExpressions!;
            var withMissingSlot = Reader(expression => ReferenceEquals(expression, parentExpression)
                ? normal(expression) with { ChildExpressions = new BindingExpressionBase?[] { children[0], null, children[1] } }
                : normal(expression));

            var result = Inspect(target, withMissingSlot);
            var parent = Assert.Single(result.Bindings);

            Assert.True(result.Degraded);
            Assert.Equal(3, parent.Children.Count);
            Assert.Equal("Ada", parent.Children[0].CurrentValue.Text);
            Assert.Equal("unknown", parent.Children[1].Kind);
            Assert.Equal("inactive", parent.Children[1].Status);
            Assert.Contains(parent.Children[1].Gaps, gap => gap.Field == "bindings.children" && gap.Reason.Contains('1'));
            Assert.Equal("Grace", parent.Children[2].CurrentValue.Text);
            return true;
        });
    }

    [Fact]
    public async Task Binding_Row_Budget_Should_Be_Shared_By_Roots_And_Children()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var text = target.Bind(TextBlock.TextProperty, ManyChildren(150));
            using var tag = target.Bind(Control.TagProperty, ManyChildren(150));

            var result = Inspect(target);

            Assert.Equal(2, result.Bindings.Count);
            Assert.Equal(BindingDiagnosticRules.MaxBindings, result.Bindings.SelectMany(Flatten).Count());
            Assert.True(result.Degraded);
            Assert.Contains(result.Gaps, gap => gap.Field == "bindings.children");
            Assert.All(result.Bindings, binding => Assert.NotEmpty(binding.Children));
            return true;
        });
    }

    [Fact]
    public async Task Nested_Bindings_Should_Stop_At_The_Depth_Limit()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var declaration = ManyChildren(1);
            for (var depth = 1; depth <= BindingDiagnosticRules.MaxBindingDepth; depth++)
            {
                declaration = new MultiBinding { StringFormat = "{0}", Bindings = { declaration } };
            }
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, declaration);

            var result = Inspect(target);
            var rows = Flatten(Assert.Single(result.Bindings)).ToArray();

            Assert.Equal(BindingDiagnosticRules.MaxBindingDepth, rows.Length);
            Assert.True(result.Degraded);
            Assert.Empty(rows[^1].Children);
            Assert.Contains(rows[^1].Gaps, gap => gap.Field == "bindings.children");
            return true;
        });
    }

    [Fact]
    public async Task Cyclic_Child_References_Should_Not_Be_Read_Repeatedly()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, ManyChildren(1));
            var normal = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require();
            var reads = 0;
            var cyclic = Reader(expression =>
            {
                reads++;
                return normal(expression) with { ChildExpressions = new BindingExpressionBase?[] { expression } };
            });

            var result = Inspect(target, cyclic);

            Assert.Equal(1, reads);
            Assert.True(result.Degraded);
            Assert.Contains(result.Gaps, gap => gap.Field == "bindings.children"
                && gap.Reason.Contains("cycl", StringComparison.OrdinalIgnoreCase));
            return true;
        });
    }

    [Fact]
    public async Task Exception_Budget_Should_Be_Shared_Across_Child_Bindings()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            using var attachment = target.Bind(TextBlock.TextProperty, ManyChildren(BindingDiagnosticRules.MaxExceptionNodes + 2));
            var normal = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require();
            var withErrors = Reader(expression =>
            {
                var info = normal(expression);
                return info.Kind == "binding"
                    ? info with
                    {
                        ErrorType = "Error",
                        RetainedException = new InvalidOperationException("retained child error"),
                    }
                    : info;
            });

            var result = Inspect(target, withErrors);
            var errors = Assert.Single(result.Bindings).Children.SelectMany(child => child.Errors).ToArray();

            Assert.Equal(BindingDiagnosticRules.MaxExceptionNodes + 2, errors.Length);
            Assert.Equal(BindingDiagnosticRules.MaxExceptionNodes,
                errors.Where(error => error.Exception is not null).SelectMany(error => Flatten(error.Exception!)).Count());
            Assert.Contains(errors, error => error.Exception is null);
            Assert.Contains(result.Gaps, gap => gap.Field == "bindings.errors.raw");
            return true;
        });
    }

    private static void AssertCompositeGaps(BindingsResult result, params string[] otherGaps)
    {
        string[] expected = BindingModeTests.ExpectedMultiBindingMode is null ? ["bindings.mode", .. otherGaps] : otherGaps;
        Assert.Equal(expected.Length > 0, result.Degraded);
        Assert.Equal(expected, result.Gaps.Select(gap => gap.Field));
    }

    private static Binding From(NameSource source) => new("Name") { Source = source };

    private static MultiBinding ManyChildren(int count)
    {
        var binding = new MultiBinding { StringFormat = "{0}" };
        for (var index = 0; index < count; index++)
        {
            binding.Bindings.Add(From(new NameSource("Ada")));
        }
        return binding;
    }

    private static CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>> Reader(
        Func<BindingExpressionBase, AvaloniaBindingInfo> read)
        => CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>.Resolved("bindingDiagnostics", read);

    private static BindingsResult Inspect(
        AvaloniaObject target,
        CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>? reader = null)
    {
        var registry = new NodeRegistry();
        var service = new BindingDiagnosticsService(registry, reader ?? AvaloniaCompat.Create().GetBindingInfo);
        var snapshot = registry.BeginSnapshot();
        return service.GetBindings(new NodeRef(snapshot, registry.Record(target)));
    }

    private static IEnumerable<BindingDiagnosticDto> Flatten(BindingDiagnosticDto binding)
        => new[] { binding }.Concat(binding.Children.SelectMany(Flatten));

    private static IEnumerable<BindingExceptionDto> Flatten(BindingExceptionDto exception)
        => new[] { exception }.Concat(exception.InnerExceptions.SelectMany(Flatten));

    private sealed record NameSource(string Value)
    {
        public int Reads { get; private set; }
        public string Name { get { Reads++; return Value; } }
    }

    private sealed class JoiningConverter : IMultiValueConverter
    {
        public int Calls { get; private set; }
        public bool PropagateUnset { get; init; }

        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        {
            Calls++;
            if (PropagateUnset && values.Any(value => ReferenceEquals(value, AvaloniaProperty.UnsetValue)))
            {
                return AvaloniaProperty.UnsetValue;
            }
            return string.Join(" ", values.OfType<string>());
        }
    }

    private sealed class UnsetConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => AvaloniaProperty.UnsetValue;

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    private sealed class FailingConverter : IValueConverter
    {
        public int Calls { get; private set; }

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            Calls++;
            var exception = new InvalidOperationException("child converter failed");
            exception.Data["Input"] = value;
            throw exception;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
