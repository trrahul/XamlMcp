using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Values;

public sealed class WpfResourceServiceTests
{
    [Fact]
    public async Task Resources_Should_Follow_Nearest_Ancestor_Window_Application_And_Merged_Precedence()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var appResources = new ResourceDictionary
            {
                ["shared"] = "app",
                ["app-only"] = "app-value",
            };
            var window = new Window();
            window.Resources["shared"] = "window";
            window.Resources["window-only"] = "window-value";
            var parent = new StackPanel();
            parent.Resources["shared"] = "parent";
            var child = new Button();
            child.Resources["shared"] = "child";
            var early = new ResourceDictionary { ["merged"] = "early" };
            var late = new ResourceDictionary { ["merged"] = "late" };
            child.Resources.MergedDictionaries.Add(early);
            child.Resources.MergedDictionaries.Add(late);
            parent.Children.Add(child);
            window.Content = parent;

            var (service, nodeRef) = CreateService(child, () => appResources);
            var result = service.GetResources(new ResourcesRequest { Ref = nodeRef });

            Assert.Equal("child", Row(result, "shared").Value.Text);
            Assert.Equal("Button", Row(result, "shared").DefinedIn);
            Assert.Equal("late", Row(result, "merged").Value.Text);
            Assert.Equal("window-value", Row(result, "window-only").Value.Text);
            Assert.Equal("app-value", Row(result, "app-only").Value.Text);
            Assert.Single(result.Resources, row => row.Key == "shared");
            return 0;
        });
    }

    [Fact]
    public async Task Resources_Should_Bound_Keys_Cycles_And_Results()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var resources = new ResourceDictionary();
            resources[new InvariantKey(1.5)] = "number-key";
            resources["second"] = "two";
            var merged = new ResourceDictionary { ["third"] = "three" };
            resources.MergedDictionaries.Add(merged);
            merged.MergedDictionaries.Add(resources);
            var (service, _) = CreateService(new Button(), () => resources);

            var result = service.GetResources(new ResourcesRequest { MaxResources = 2 });

            Assert.True(result.Truncated);
            Assert.Equal(2, result.Resources.Count);
            Assert.Contains(result.Resources, row => row.Key == "1.5");
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.GetResources(
                new ResourcesRequest { MaxResources = 0 }));
            return 0;
        });
    }

    private static ResourceInfoDto Row(ResourcesResult result, string key)
        => Assert.Single(result.Resources, row => row.Key == key);

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private static (WpfResourceService Service, NodeRef Ref) CreateService(
        DependencyObject node,
        Func<ResourceDictionary?> applicationResources)
    {
        var nodes = new WpfNodeRegistry();
        var snapshot = nodes.BeginSnapshot();
        var id = nodes.Record(node);
        return (new WpfResourceService(nodes, applicationResources), new NodeRef(snapshot, id));
    }

    private sealed record InvariantKey(double Value) : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider)
            => Value.ToString(format, CultureInfo.InvariantCulture);
    }
}
