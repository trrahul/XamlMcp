using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

[Trait("Category", "Desktop")]
[Collection(LiveWinUiCollection.Name)]
public sealed class LiveWinUiInputTests
{
    private static readonly ObserveOptionsDto DisabledObservation = new() { Enabled = false };

    [WinUiDesktopFact]
    public async Task Raw_Input_Should_Drive_Every_Advertised_Kind()
    {
        await using var host = await WinUiProcessFixture.StartAsync(hidden: false);
        var tree = await host.CallResultAsync("getTree", new TreeRequest());
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        NodeRef Ref(string name) => new(snapshot, RequireNodeId(tree, name));

        var click = await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(Ref("incrementButton")),
            Kind = "click",
            Mechanism = "raw",
        });
        Assert.Equal("raw", click.GetProperty("mechanism").GetString());
        Assert.Equal("1", await WaitForPropertyText(host, Ref("counterText"), "Text", "1"));

        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(Ref("inputText")),
            Kind = "move",
            Mechanism = "raw",
            Observe = DisabledObservation,
        });
        await host.CallResultAsync("setProp", new SetPropRequest
        {
            Target = Target(Ref("pointerStatus")),
            Name = "Text",
            Value = new ValueDto(ValueKind.String, "pointer-idle", null, null, false),
            Observe = DisabledObservation,
        });
        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(Ref("incrementButton")),
            Kind = "move",
            Mechanism = "raw",
        });
        Assert.Equal("pointer-moved", await WaitForPropertyText(
            host, Ref("pointerStatus"), "Text", "pointer-moved"));

        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(Ref("rootScroll")),
            Kind = "wheel",
            DeltaY = -120,
            Mechanism = "raw",
        });
        Assert.StartsWith("wheel:", await WaitForPropertyText(
            host, Ref("wheelStatus"), "Text", value => value?.StartsWith("wheel:") == true));

        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(Ref("incrementButton")),
            Kind = "key",
            Key = "A",
            Mechanism = "raw",
        });
        Assert.Contains("A", await WaitForPropertyText(
            host, Ref("keyStatus"), "Text", value => value?.Contains('A') == true));

        await host.CallResultAsync("setProp", new SetPropRequest
        {
            Target = Target(Ref("inputText")),
            Name = "Text",
            Value = new ValueDto(ValueKind.String, "", null, null, false),
            Observe = DisabledObservation,
        });
        var typed = await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(Ref("inputText")),
            Kind = "type",
            Text = "winui-input😀",
            Mechanism = "raw",
        });
        Assert.Equal("raw", typed.GetProperty("mechanism").GetString());
        Assert.True(typed.TryGetProperty("digest", out _));
        Assert.Equal("winui-input😀", await WaitForPropertyText(
            host, Ref("inputText"), "Text", "winui-input😀"));
    }

    [WinUiDesktopFact]
    public async Task Raw_Input_Should_Drive_An_Owned_Windowed_Popup()
    {
        await using var host = await WinUiProcessFixture.StartAsync(hidden: false);
        var tree = await host.CallResultAsync("getTree", new TreeRequest());
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var combo = new NodeRef(snapshot, RequireNodeId(tree, "windowedPopupCombo"));

        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(combo),
            Kind = "click",
            Mechanism = "raw",
            Observe = DisabledObservation,
        });

        JsonElement popupTree = default;
        int? popupItemId = null;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline && popupItemId is null)
        {
            popupTree = await host.CallResultAsync("getTree", new TreeRequest());
            popupItemId = TryNodeId(popupTree, "windowedPopupItem");
            if (popupItemId is null) await Task.Delay(50);
        }
        Assert.True(popupItemId.HasValue, "The windowed ComboBox popup did not enter the tree.");
        var popupSnapshot = popupTree.GetProperty("snapshotId").GetInt64();
        var popupItem = new NodeRef(popupSnapshot, popupItemId.Value);
        var popupStatus = new NodeRef(
            popupSnapshot,
            RequireNodeId(popupTree, "popupStatus"));

        host.Process.Refresh();
        var owner = host.Process.MainWindowHandle;
        var popup = OwnedPopupWindowProbe.FindVisibleOwnedPopup(host.Process.Id, owner);
        Assert.True(OwnedPopupWindowProbe.OwnerChainReaches(popup, owner));
        OwnedPopupWindowProbe.MakeForeground(popup);
        Assert.Equal(popup, OwnedPopupWindowProbe.ForegroundRoot());

        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(popupItem),
            Kind = "move",
            Mechanism = "raw",
            Observe = DisabledObservation,
        });
        Assert.Equal(
            "popup-ready",
            await WaitForPropertyText(host, popupStatus, "Text", "popup-ready"));
        var cursorRoot = OwnedPopupWindowProbe.RootWindowFromCursor();
        Assert.True(OwnedPopupWindowProbe.OwnerChainReaches(cursorRoot, owner));

        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(popupItem),
            Kind = "click",
            Mechanism = "raw",
        });
        var selected = await WaitForPropertyText(
            host, popupStatus, "Text", "selected:popup target");
        if (selected != "selected:popup target")
        {
            // WinUI can replace its owned popup HWND while applying hover visuals. Retry once
            // against a fresh node snapshot rather than pinning the transient native window.
            var retryTree = await host.CallResultAsync("getTree", new TreeRequest());
            var retryItem = new NodeRef(
                retryTree.GetProperty("snapshotId").GetInt64(),
                RequireNodeId(retryTree, "windowedPopupItem"));
            await host.CallResultAsync("input", new InputRequest
            {
                Target = Target(retryItem),
                Kind = "click",
                Mechanism = "raw",
            });
            selected = await WaitForPropertyText(
                host, popupStatus, "Text", "selected:popup target");
        }
        Assert.Equal("selected:popup target", selected);
    }

    [WinUiDesktopFact]
    public async Task Raw_Input_Should_Reject_Live_Focus_And_Foreign_Overlay_Failures()
    {
        await using var host = await WinUiProcessFixture.StartAsync(hidden: false);
        var tree = await host.CallResultAsync("getTree", new TreeRequest());
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var renderProbe = new NodeRef(snapshot, RequireNodeId(tree, "renderProbe"));

        var focusError = await host.CallErrorAsync("input", new InputRequest
        {
            Target = Target(renderProbe),
            Kind = "key",
            Key = "A",
            Mechanism = "raw",
        });
        Assert.Equal(
            (int)InspectorErrorCode.CannotExecute,
            focusError.GetProperty("code").GetInt32());

        host.Process.Refresh();
        using var overlay = ForeignOverlayWindow.CoverClientPoint(
            host.Process.MainWindowHandle,
            clientDipX: 100,
            clientDipY: 100);
        var overlayError = await host.CallErrorAsync("input", new InputRequest
        {
            X = 100,
            Y = 100,
            Kind = "move",
            Mechanism = "raw",
        });
        Assert.Equal(
            (int)InspectorErrorCode.CannotExecute,
            overlayError.GetProperty("code").GetInt32());
    }

    private static async Task<string?> PropertyText(
        WinUiProcessFixture host,
        NodeRef nodeRef,
        string propertyName)
    {
        var result = await host.CallResultAsync("getProps", new PropsRequest
        {
            Target = Target(nodeRef),
            Filter = propertyName,
        });
        var property = result.GetProperty("properties").EnumerateArray().Single(row =>
            string.Equals(row.GetProperty("name").GetString(), propertyName, StringComparison.Ordinal));
        return property.GetProperty("value").GetProperty("text").GetString();
    }

    private static TargetDto Target(NodeRef reference)
        => new() { SnapshotId = reference.SnapshotId, NodeId = reference.NodeId };

    private static Task<string?> WaitForPropertyText(
        WinUiProcessFixture host,
        NodeRef nodeRef,
        string propertyName,
        string expected)
        => WaitForPropertyText(
            host,
            nodeRef,
            propertyName,
            value => string.Equals(value, expected, StringComparison.Ordinal));

    private static async Task<string?> WaitForPropertyText(
        WinUiProcessFixture host,
        NodeRef nodeRef,
        string propertyName,
        Func<string?, bool> predicate)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        string? value;
        do
        {
            value = await PropertyText(host, nodeRef, propertyName);
            if (predicate(value)) { return value; }
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);
        return value;
    }

    private static int RequireNodeId(JsonElement element, string name)
        => TryNodeId(element, name)
            ?? throw new InvalidOperationException($"Node '{name}' was not found.");

    private static int? TryNodeId(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var nodeName) && nodeName.GetString() == name
                && element.TryGetProperty("nodeId", out var nodeId))
            {
                return nodeId.GetInt32();
            }
            foreach (var property in element.EnumerateObject())
            {
                if (TryNodeId(property.Value, name) is { } found) { return found; }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                if (TryNodeId(child, name) is { } found) { return found; }
            }
        }
        return null;
    }
}
