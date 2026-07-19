using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Values;
using Xunit;

namespace XamlMcp.WinUI.Tests.Values;

public sealed class WinUiResourceServiceTests
{
    [Fact]
    public async Task Resources_Should_Follow_Nearest_Ancestor_Application_Merged_And_Theme_Precedence()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var parent = new StackPanel();
            var child = new Button();
            parent.Children.Add(child);
            root.Children.Add(parent);
            var app = new ResourceDictionary { ["shared"] = "app", ["app-only"] = "app-value" };
            parent.Resources["shared"] = "parent";
            child.Resources["shared"] = "child";
            var early = new ResourceDictionary { ["merged"] = "early" };
            var late = new ResourceDictionary { ["merged"] = "late" };
            child.Resources.MergedDictionaries.Add(early);
            child.Resources.MergedDictionaries.Add(late);
            child.Resources.ThemeDictionaries["Default"] = new ResourceDictionary { ["theme"] = "default" };
            child.Resources.ThemeDictionaries["Dark"] = new ResourceDictionary { ["theme"] = "dark" };
            child.RequestedTheme = ElementTheme.Dark;
            try
            {
                var (service, nodeRef) = CreateService(child, () => app);
                var result = service.GetResources(new ResourcesRequest { Ref = nodeRef });

                Assert.Equal("child", Row(result, "shared").Value.Text);
                Assert.Equal("Button", Row(result, "shared").DefinedIn);
                Assert.Equal("late", Row(result, "merged").Value.Text);
                Assert.Equal("dark", Row(result, "theme").Value.Text);
                Assert.Equal("app-value", Row(result, "app-only").Value.Text);
                Assert.Single(result.Resources, row => row.Key == "shared");
            }
            finally { root.Children.Remove(parent); }
            return true;
        });
    }

    [Fact]
    public async Task Resources_Should_Bound_Keys_Result_Count_And_Respect_Platform_Cycle_Rejection()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var resources = new ResourceDictionary
            {
                [new string('k', 300)] = "long-key",
                ["second"] = "two",
            };
            var merged = new ResourceDictionary { ["third"] = "three" };
            resources.MergedDictionaries.Add(merged);
            Assert.ThrowsAny<Exception>(() => merged.MergedDictionaries.Add(resources));
            var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
            var service = new WinUiResourceService(nodes, () => resources);

            var result = service.GetResources(new ResourcesRequest { MaxResources = 2 });

            Assert.True(result.Truncated);
            Assert.Equal(2, result.Resources.Count);
            Assert.Contains(result.Resources, row => row.Key.Length == 256);
            AssertCode(InspectorErrorCode.InvalidQuery,
                () => service.GetResources(new ResourcesRequest { MaxResources = 0 }));
            return true;
        });
    }

    private static ResourceInfoDto Row(ResourcesResult result, string key)
        => Assert.Single(result.Resources, row => row.Key == key);

    private static (WinUiResourceService Service, NodeRef Ref) CreateService(
        DependencyObject node,
        Func<ResourceDictionary?> applicationResources)
    {
        var nodes = new WinUiNodeRegistry(node.DispatcherQueue);
        var snapshot = nodes.BeginSnapshot();
        var id = nodes.Record(node);
        return (new WinUiResourceService(nodes, applicationResources), new NodeRef(snapshot, id));
    }

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);
}
