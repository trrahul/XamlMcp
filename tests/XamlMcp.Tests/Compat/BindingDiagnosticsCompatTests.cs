using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using XamlMcp.Avalonia.Compat;
using Xunit;

namespace XamlMcp.Tests.Compat;

public class BindingDiagnosticsCompatTests
{
    [Fact]
    public void Binding_Diagnostics_Capability_Should_Be_Required_At_Construction()
    {
        var parameter = typeof(CompatCapabilities).GetConstructors().Single()
            .GetParameters().Single(candidate => candidate.Name == "BindingDiagnostics");

        Assert.False(parameter.HasDefaultValue);
    }

    [Fact]
    public void Binding_Diagnostics_Should_Resolve_On_This_Avalonia_Line()
    {
        var compat = AvaloniaCompat.Create();

        Assert.True(compat.GetBindingInfo.IsResolved, compat.GetBindingInfo.FailureReason);
        Assert.True(compat.Capabilities.BindingDiagnostics);
    }

    [Fact]
    public async Task Compat_Should_Normalize_A_Healthy_Runtime_Binding()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock { DataContext = new Person("Ada") };
            target.Bind(TextBlock.TextProperty, new Binding("Name"));

            var expression = BindingOperations.GetBindingExpressionBase(target, TextBlock.TextProperty);
            Assert.NotNull(expression);
            var info = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require()(expression);

            Assert.Equal("binding", info.Kind);
            Assert.Equal("Text", info.TargetProperty);
            Assert.Equal("Name", info.Path);
            Assert.Contains("Name", info.FrameworkDescription);
            Assert.Equal(typeof(Person).FullName, info.SourceType);
            Assert.Equal("Ada", info.CurrentValue);
            Assert.False(info.CurrentValueIsUnset);
            Assert.True(info.IsRunning);
            Assert.Equal("None", info.ErrorType);
            Assert.Equal("present", info.LeafSourceState);
            Assert.False(info.LeafValueIsUnset);
            return true;
        });
    }

    [Fact]
    public async Task Compat_Should_Preserve_Facts_That_Distinguish_Common_Failures()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var read = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require();

            var missingSource = Bound(new Binding("Name"));
            var missingInfo = read(Expression(missingSource));
            Assert.Equal("null", missingInfo.LeafSourceState);
            Assert.True(missingInfo.CurrentValueIsUnset);

            var wrongPath = Bound(new Binding("Missing"), new Person("Ada"));
            var pathInfo = read(Expression(wrongPath));
            Assert.Equal("present", pathInfo.LeafSourceState);
            Assert.True(pathInfo.LeafValueIsUnset);

            var converterFailure = Bound(
                new Binding("Name") { Converter = ThrowingConverter.Instance },
                new Person("Ada"));
            var converterInfo = read(Expression(converterFailure));
            Assert.Equal(typeof(ThrowingConverter).FullName, converterInfo.ConverterType);
            Assert.False(converterInfo.LeafValueIsUnset);
            Assert.True(converterInfo.CurrentValueIsUnset);
            return true;
        });
    }

    [Fact]
    public void Compat_Source_Should_Not_Read_Private_Members_Or_Fields()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var source = File.ReadAllText(Path.Combine(
            directory.FullName, "src", "XamlMcp.Avalonia", "Compat", "BindingDiagnosticsCompat.cs"));
        Assert.DoesNotContain("BindingFlags.NonPublic", source, StringComparison.Ordinal);
        Assert.DoesNotContain("GetField(", source, StringComparison.Ordinal);
    }

    private static TextBlock Bound(Binding binding, object? dataContext = null)
    {
        var target = new TextBlock { DataContext = dataContext };
        target.Bind(TextBlock.TextProperty, binding);
        _ = target.Text;
        return target;
    }

    private static BindingExpressionBase Expression(TextBlock target)
    {
        var expression = BindingOperations.GetBindingExpressionBase(target, TextBlock.TextProperty);
        Assert.NotNull(expression);
        return expression;
    }

    private sealed record Person(string Name);

    private sealed class ThrowingConverter : IValueConverter
    {
        public static ThrowingConverter Instance { get; } = new();

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new InvalidOperationException("converter boom");

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
