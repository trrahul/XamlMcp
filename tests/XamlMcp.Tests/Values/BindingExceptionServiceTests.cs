using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public sealed class BindingExceptionServiceTests
{
    [Fact]
    public async Task Binding_Diagnostics_Should_Retain_Converter_Exception_And_Not_Reevaluate_It()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var converter = new CountingConverter();
            var target = new TextBlock { DataContext = new Person("Ada") };
            target.Bind(TextBlock.TextProperty, new Binding("Name") { Converter = converter });
            var callsBeforeInspection = converter.Calls;
            var expression = BindingOperations.GetBindingExpressionBase(target, TextBlock.TextProperty)!;
            var retained = BindingExceptionCompat.ResolveGetException().Require()(expression);
            var result = Inspect(target);

            Assert.Equal(callsBeforeInspection, converter.Calls);
            Assert.IsType<InvalidCastException>(retained);
            var error = Assert.Single(Assert.Single(result.Bindings).Errors);
            Assert.Equal("converter-error", error.Category);
            Assert.NotNull(error.Exception);
            Assert.Equal(typeof(InvalidCastException).FullName, error.Exception.Type);
            var inner = Assert.Single(error.Exception.InnerExceptions);
            Assert.Equal(typeof(InvalidOperationException).FullName, inner.Type);
            Assert.Equal("converter boom", inner.Message);
            Assert.Contains(nameof(CountingConverter.Convert), inner.StackTrace);
            Assert.Equal("conversion cause", Assert.Single(inner.InnerExceptions).Message);
            Assert.Equal("Ada", Assert.Single(inner.Data!.Entries, entry => entry.Key.Value == "Input").Value.Value);
            Assert.Equal(typeof(string).FullName,
                Assert.Single(inner.Data.Entries, entry => entry.Key.Value == "Input").Value.Type);
            var roundTrip = JsonSerializer.Deserialize<BindingsResult>(
                JsonSerializer.Serialize(result, InspectorJson.Options), InspectorJson.Options)!;
            var roundTripInner = Assert.Single(Assert.Single(Assert.Single(roundTrip.Bindings).Errors).Exception!.InnerExceptions);
            Assert.Equal("Ada", Assert.Single(roundTripInner.Data!.Entries, entry => entry.Key.Value == "Input").Value.Value);
            Assert.DoesNotContain(result.Gaps, gap => gap.Field == "bindings.errors.raw");

            converter.Fail = false;
            target.DataContext = new Person("Grace");
            var recovered = Inspect(target);
            Assert.Empty(Assert.Single(recovered.Bindings).Errors);
            Assert.Null(BindingExceptionCompat.ResolveGetException().Require()(expression));
            Assert.DoesNotContain(recovered.Gaps, gap => gap.Field == "bindings.errors.raw");
            return true;
        });
    }

    [Fact]
    public async Task Binding_Diagnostics_Should_Expose_A_Retained_Validation_Aggregate()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBox { DataContext = new ValidatingPerson() };
            target.Bind(TextBox.TextProperty, new Binding("Name")
            {
                Mode = BindingMode.TwoWay,
            });
            target.Text = "invalid";

            var result = Inspect(target);
            var binding = Assert.Single(result.Bindings);
            var error = Assert.Single(binding.Errors);

            Assert.Equal("validation-error", binding.Status);
            Assert.Equal("validation-error", error.Category);
            Assert.Equal(typeof(AggregateException).FullName, error.Exception!.Type);
            Assert.Equal(new[] { "first validation failure", "second validation failure" },
                error.Exception.InnerExceptions.Select(exception => exception.Message));
            Assert.Equal(new[] { "required", "format" }, error.Exception.InnerExceptions.Select(exception =>
                Assert.Single(exception.Data!.Entries, entry => entry.Key.Value == "Rule").Value.Value));
            Assert.DoesNotContain(result.Gaps, gap => gap.Field == "bindings.errors.raw");
            return true;
        });
    }

    [Fact]
    public async Task Binding_Diagnostics_Should_Report_An_Accurate_Gap_When_No_Exception_Is_Retained()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock { DataContext = new Person("Ada") };
            target.Bind(TextBlock.TextProperty, new Binding("Name"));
            var normal = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require();
            var read = CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>.Resolved(
                "bindingDiagnostics", expression => normal(expression) with
                {
                    ErrorType = "Error",
                    RetainedException = null,
                });
            var registry = new NodeRegistry();
            var service = new BindingDiagnosticsService(registry, read);
            var snapshot = registry.BeginSnapshot();

            var result = service.GetBindings(new NodeRef(snapshot, registry.Record(target)));

            Assert.Null(Assert.Single(Assert.Single(result.Bindings).Errors).Exception);
            Assert.Contains(result.Gaps, gap => gap.Field == "bindings.errors.raw"
                && gap.Reason.Contains("did not retain", StringComparison.Ordinal));
            return true;
        });
    }

    private static BindingsResult Inspect(AvaloniaObject target)
    {
        var registry = new NodeRegistry();
        var service = new BindingDiagnosticsService(registry, AvaloniaCompat.Create().GetBindingInfo);
        var snapshot = registry.BeginSnapshot();
        return service.GetBindings(new NodeRef(snapshot, registry.Record(target)));
    }

    private sealed record Person(string Name);

    private sealed class CountingConverter : IValueConverter
    {
        public int Calls { get; private set; }
        public bool Fail { get; set; } = true;

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            Calls++;
            if (Fail)
            {
                var exception = new InvalidOperationException("converter boom", new ArgumentException("conversion cause"));
                exception.Data["Input"] = value;
                exception.Data["TargetType"] = targetType.FullName;
                throw exception;
            }
            return value;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    private sealed class ValidatingPerson
    {
        public string Name
        {
            get => "Ada";
            set
            {
                var first = new InvalidOperationException("first validation failure");
                first.Data["Rule"] = "required";
                var second = new ArgumentException("second validation failure");
                second.Data["Rule"] = "format";
                throw new AggregateException(first, second);
            }
        }
    }
}
