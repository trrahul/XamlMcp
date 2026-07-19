using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Values;

public sealed class MauiResourceServiceTests
{
    [Fact]
    public void Calling_GetResources_Should_Use_Nearest_First_Precedence()
    {
        var parent = new ContentView();
        var child = new Label();
        parent.Content = child;
        child.Resources["tone"] = "near";
        parent.Resources["tone"] = "far";
        parent.Resources["parentOnly"] = 2;
        var application = new ResourceDictionary
        {
            ["tone"] = "application",
            ["appOnly"] = true,
        };
        var (service, reference) = Create(child, application);

        var result = service.GetResources(new ResourcesRequest { Ref = reference });

        Assert.Equal("near", Assert.Single(result.Resources, row => row.Key == "tone").Value.Text);
        Assert.Contains(result.Resources, row => row.Key == "parentOnly");
        Assert.Contains(result.Resources, row => row.Key == "appOnly");
    }

    [Fact]
    public void Calling_GetResources_Should_Include_Merged_Dictionaries()
    {
        var child = new Label();
        child.Resources.MergedDictionaries.Add(new ResourceDictionary { ["merged"] = "yes" });
        var (service, reference) = Create(child, new ResourceDictionary());

        var result = service.GetResources(new ResourcesRequest { Ref = reference });

        Assert.Equal("yes", Assert.Single(result.Resources, row => row.Key == "merged").Value.Text);
    }

    [Fact]
    public void Calling_GetResources_With_A_Cap_Should_Report_Truncation()
    {
        var child = new Label();
        child.Resources["one"] = 1;
        child.Resources["two"] = 2;
        var (service, reference) = Create(child, new ResourceDictionary());

        var result = service.GetResources(new ResourcesRequest { Ref = reference, MaxResources = 1 });

        Assert.Single(result.Resources);
        Assert.True(result.Truncated);
    }

    [Fact]
    public void Calling_GetResources_With_A_Nonpositive_Cap_Should_Return_Invalid_Query()
    {
        var (service, _) = Create(new Label(), new ResourceDictionary());

        var exception = Assert.Throws<InspectorRpcException>(
            () => service.GetResources(new ResourcesRequest { MaxResources = 0 }));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    private static (MauiResourceService Service, NodeRef Ref) Create(
        Label child,
        ResourceDictionary application)
    {
        var registry = new MauiNodeRegistry();
        var snapshot = registry.BeginSnapshot();
        var nodeId = registry.Record(child);
        return (
            new MauiResourceService(registry, () => application),
            new NodeRef(snapshot, nodeId));
    }
}
