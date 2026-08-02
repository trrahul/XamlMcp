using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Values;

public sealed class MauiPropertyServiceTests
{
    [Theory]
    [InlineData(true, null, null, true)]
    [InlineData(false, true, null, false)]
    [InlineData(null, true, null, true)]
    [InlineData(null, false, null, false)]
    [InlineData(false, false, "1", true)]
    [InlineData(null, null, "1", true)]
    [InlineData(null, null, null, false)]
    public void Diagnostics_Enablement_Should_Follow_Maui_Runtime_And_Environment_Rules(
        bool? mauiSwitch,
        bool? generalSwitch,
        string? environment,
        bool expected)
    {
        bool? ReadSwitch(string name) => name switch
        {
            "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics" => mauiSwitch,
            "Microsoft.Maui.RuntimeFeature.EnableDiagnostics" => generalSwitch,
            _ => null,
        };

        Assert.Equal(expected, MauiSourceLocationProvider.DiagnosticsEnabled(ReadSwitch, environment));
    }

    [Fact]
    public void Calling_GetProps_Should_Include_Enabled_Source_Metadata()
    {
        var registry = new MauiNodeRegistry();
        var snapshot = registry.BeginSnapshot();
        var view = new FixtureView();
        var reference = new NodeRef(snapshot, registry.Record(view));
        var service = new MauiPropertyService(
            registry,
            sourceLocationsEnabled: true,
            _ => new SourceLocationDto("MainPage.xaml", 7, 5, true));

        var result = service.GetProps(new PropsRequest { Ref = reference });

        Assert.Equal(new SourceLocationDto("MainPage.xaml", 7, 5, true), result.SourceLocation);
        Assert.True(service.SourceLocationsEnabled);
    }

    [Fact]
    public void Calling_GetProps_Should_Include_Public_Inherited_And_Own_Bindable_Properties()
    {
        var (service, reference, _) = Create();

        var result = service.GetProps(new PropsRequest { Ref = reference });

        Assert.Contains(result.Properties, row => row.Name == nameof(FixtureView.Title));
        Assert.Contains(result.Properties, row => row.Name == nameof(VisualElement.IsVisible));
    }

    [Fact]
    public void Calling_GetProps_With_A_Filter_Should_Use_Case_Insensitive_Substring_Matching()
    {
        var (service, reference, _) = Create();

        var result = service.GetProps(new PropsRequest { Ref = reference, Filter = "tit" });

        Assert.Single(result.Properties, row => row.Name == nameof(FixtureView.Title));
    }

    [Fact]
    public void Calling_GetProps_Should_Distinguish_Default_And_Local_Values()
    {
        var (service, reference, view) = Create();
        var initial = Assert.Single(
            service.GetProps(new PropsRequest { Ref = reference }).Properties,
            row => row.Name == nameof(FixtureView.Title));
        view.Title = "local";

        var local = Assert.Single(
            service.GetProps(new PropsRequest { Ref = reference }).Properties,
            row => row.Name == nameof(FixtureView.Title));

        Assert.Equal("Default", initial.Priority);
        Assert.Equal("default", initial.Value.Text);
        Assert.Equal("Local", local.Priority);
        Assert.Equal("local", local.Value.Text);
    }

    [Fact]
    public void Calling_SetProp_And_Clear_Should_Round_Trip_The_Value()
    {
        var (service, reference, view) = Create();

        var set = service.SetProp(new SetPropRequest
        {
            Ref = reference,
            Name = nameof(FixtureView.Title),
            Value = new ValueDto(ValueKind.String, "changed", null, null, false),
        });
        var clear = service.SetProp(new SetPropRequest
        {
            Ref = reference,
            Name = nameof(FixtureView.Title),
            Value = new ValueDto(ValueKind.Unset, null, null, null, false),
        });

        Assert.Equal("changed", set.EffectiveValue.Text);
        Assert.Equal("Local", set.NewPriority);
        Assert.Equal("default", view.Title);
        Assert.Equal("Default", clear.NewPriority);
    }

    [Fact]
    public void Calling_SetProp_On_A_ReadOnly_Property_Should_Return_Not_Settable()
    {
        var (service, reference, _) = Create();

        var exception = Assert.Throws<InspectorRpcException>(() => service.SetProp(new SetPropRequest
        {
            Ref = reference,
            Name = "ReadOnlyValue",
            Value = new ValueDto(ValueKind.String, "no", null, null, false),
        }));

        Assert.Equal(InspectorErrorCode.NotSettable, exception.Code);
    }

    [Fact]
    public void Calling_SetProp_With_A_Missing_Property_Should_Return_Invalid_Query()
    {
        var (service, reference, _) = Create();

        var exception = Assert.Throws<InspectorRpcException>(() => service.SetProp(new SetPropRequest
        {
            Ref = reference,
            Name = "Missing",
            Value = new ValueDto(ValueKind.String, "no", null, null, false),
        }));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Fact]
    public async Task Calling_GetProps_Should_Append_Platform_Patterns_Only_For_A_Current_View()
    {
        var (service, reference, _) = CreateWithPlatform(isCurrent: true);

        var result = await service.GetPropsAsync(new PropsRequest { Ref = reference });

        Assert.Equal(["invoke", "select"], result.Patterns);
    }

    [Fact]
    public async Task Calling_GetProps_For_A_Detached_View_Should_Keep_Logical_Props_Without_Platform_Patterns()
    {
        var (service, reference, _) = CreateWithPlatform(isCurrent: false);

        var result = await service.GetPropsAsync(new PropsRequest { Ref = reference });

        Assert.Empty(result.Patterns);
    }

    [Fact]
    public async Task Calling_GetProps_When_Platform_Patterns_Fail_Should_Keep_Logical_Props()
    {
        var (service, reference, _) = CreateWithPlatform(
            isCurrent: true,
            new ThrowingPatternsActionBackend(new ObjectDisposedException("platform view")));

        var result = await service.GetPropsAsync(new PropsRequest { Ref = reference });

        Assert.Contains(result.Properties, row => row.Name == nameof(FixtureView.Title));
        Assert.Empty(result.Patterns);
    }

    [Fact]
    public async Task Calling_GetProps_When_Platform_Patterns_Are_Canceled_Should_Propagate_Cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var (service, reference, _) = CreateWithPlatform(
            isCurrent: true,
            new ThrowingPatternsActionBackend(
                new OperationCanceledException(cancellation.Token)));

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GetPropsAsync(
                new PropsRequest { Ref = reference },
                cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    private static (MauiPropertyService Service, NodeRef Ref, FixtureView View) Create()
    {
        var registry = new MauiNodeRegistry();
        var snapshot = registry.BeginSnapshot();
        var view = new FixtureView();
        var nodeId = registry.Record(view);
        return (new MauiPropertyService(registry), new NodeRef(snapshot, nodeId), view);
    }

    private static (MauiPropertyService Service, NodeRef Ref, FixtureView View) CreateWithPlatform(
        bool isCurrent,
        IMauiActionBackend? action = null)
    {
        var registry = new MauiNodeRegistry();
        var snapshot = registry.BeginSnapshot();
        var view = new FixtureView();
        var nodeId = registry.Record(view);
        var resolver = new StubResolver(view, isCurrent);
        return (
            new MauiPropertyService(registry, resolver, action ?? new StubActionBackend()),
            new NodeRef(snapshot, nodeId),
            view);
    }

    private sealed class StubResolver(IVisualTreeElement element, bool isCurrent)
        : IMauiPlatformViewResolver
    {
        public ValueTask<MauiPlatformViewLease> ResolveAsync(
            IVisualTreeElement requested,
            CancellationToken cancellationToken)
            => ValueTask.FromResult(new MauiPlatformViewLease(
                requested,
                platformView: new object(),
                owner: element,
                isCurrent: () => isCurrent));
    }

    private sealed class StubActionBackend : IMauiActionBackend
    {
        public IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target) => ["invoke", "select"];

        public Task<ActionResult> InvokeAsync(
            MauiPlatformViewLease target,
            ActionRequest request,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class ThrowingPatternsActionBackend(Exception exception) : IMauiActionBackend
    {
        public IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target) => throw exception;

        public Task<ActionResult> InvokeAsync(
            MauiPlatformViewLease target,
            ActionRequest request,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FixtureView : ContentView
    {
        public static readonly BindableProperty TitleProperty = BindableProperty.Create(
            nameof(Title),
            typeof(string),
            typeof(FixtureView),
            "default");

        private static readonly BindablePropertyKey ReadOnlyValuePropertyKey =
            BindableProperty.CreateReadOnly(
                "ReadOnlyValue",
                typeof(string),
                typeof(FixtureView),
                "read-only");

        public static readonly BindableProperty ReadOnlyValueProperty =
            ReadOnlyValuePropertyKey.BindableProperty;

        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        public string ReadOnlyValue => (string)GetValue(ReadOnlyValueProperty);
    }
}
