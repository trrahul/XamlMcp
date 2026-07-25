using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Unsupported;
using Xunit;

namespace XamlMcp.Maui.Tests.Composition;

public sealed class MauiCompositionTests
{
    [Fact]
    public void Shared_Platform_Contracts_Should_Not_Expose_Windows_Android_Or_UIKit_Types()
    {
        Type[] contracts =
        [
            typeof(IMauiPlatformLifecycle),
            typeof(IMauiPlatformDispatcher),
            typeof(IMauiPlatformViewResolver),
            typeof(IMauiScreenshotBackend),
            typeof(IMauiInputBackend),
            typeof(IMauiActionBackend),
            typeof(IMauiPackagedFileBackend),
            typeof(IMauiPlatformJournal),
            typeof(IMauiAgentHost),
        ];

        var exposedTypes = contracts
            .SelectMany(contract => contract.GetMethods())
            .SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType)
                .Append(method.ReturnType))
            .SelectMany(Flatten)
            .Distinct()
            .ToArray();

        Assert.DoesNotContain(exposedTypes, type =>
            type.FullName?.StartsWith("Microsoft.UI.", StringComparison.Ordinal) == true
            || type.FullName?.StartsWith("Android.", StringComparison.Ordinal) == true
            || type.FullName?.StartsWith("UIKit.", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Unsupported_Composition_Should_Have_One_Capability_And_Route_Table()
    {
        var composition = MauiInspectorComposition.Create(
            new MauiDispatcher(new InlineDispatcher()),
            new StaticRoots(new Button()),
            applicationResources: static () => null,
            UnsupportedMauiPlatform.Services);
        var endpoint = new MauiInspectorEndpoint(composition);

        var capabilities = endpoint.BuildCapabilities();
        var descriptors = endpoint.Descriptors;

        Assert.Equal(
            descriptors.Select(descriptor => descriptor.CapabilityKey)
                .OrderBy(key => key, StringComparer.Ordinal),
            capabilities.Tools.Keys.OrderBy(key => key, StringComparer.Ordinal));
        Assert.All(
            descriptors.Where(descriptor => descriptor.Method is not null),
            descriptor => Assert.Equal(descriptor.Enabled, descriptor.Handler is not null));
        Assert.False(capabilities.Tools["screenshot"]);
        Assert.False(capabilities.Tools["input"]);
        Assert.False(capabilities.Tools["input-raw"]);
    }

    [Fact]
    public void Unsupported_Composition_Should_Keep_Shared_Logical_Routes_Available()
    {
        var composition = MauiInspectorComposition.Create(
            new MauiDispatcher(new InlineDispatcher()),
            new StaticRoots(new Button()),
            applicationResources: static () => null,
            UnsupportedMauiPlatform.Services);

        var capabilities = new MauiInspectorEndpoint(composition).BuildCapabilities();

        Assert.True(capabilities.Tools["tree"]);
        Assert.True(capabilities.Tools["props"]);
        Assert.True(capabilities.Tools["action.command"]);
        Assert.False(capabilities.Tools["pseudo-class"]);
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        yield return type;
        if (type.IsArray)
        {
            foreach (var nested in Flatten(type.GetElementType()!))
            {
                yield return nested;
            }
        }
        foreach (var argument in type.GetGenericArguments())
        {
            foreach (var nested in Flatten(argument))
            {
                yield return nested;
            }
        }
    }

    private sealed class StaticRoots(params IVisualTreeElement[] roots) : IMauiRootsProvider
    {
        public IReadOnlyList<IVisualTreeElement> GetRoots() => roots;
    }

    private sealed class InlineDispatcher : IDispatcher
    {
        public bool IsDispatchRequired => false;
        public bool Dispatch(Action action) { action(); return true; }
        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
        public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
    }
}
