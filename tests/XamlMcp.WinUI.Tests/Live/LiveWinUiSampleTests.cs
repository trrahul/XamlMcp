using System.Diagnostics;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

internal sealed class WinUiSampleFactAttribute : FactAttribute
{
    public WinUiSampleFactAttribute()
    {
#if !DEBUG
        Skip = "WinUiSampleApp attaches XamlMcp only in Debug builds.";
#endif
    }
}

public sealed class WinUiSampleAgentDiagnostics
{
    [WinUiSampleFact]
    public async Task Sample_Should_Authenticate_A_Direct_Agent_Connection()
    {
        await using var host = await WinUiProcessFixture.StartSampleAsync(connect: true);

        var capabilities = await host.CallResultAsync("getCapabilities");

        Assert.Equal("winui", capabilities.GetProperty("frameworkId").GetString());
    }
}

[Collection(WinUiSampleMcpFixture.CollectionName)]
public sealed class LiveWinUiSampleTests(WinUiSampleMcpFixture fixture)
{
    [WinUiSampleFact]
    public async Task Sample_Should_Attach_Through_The_Real_Mcp_Server()
    {
        var apps = await LiveWinUiMcpTests.CallText(fixture.Client, "list-apps");

        Assert.Contains(
            $"\"pid\":{fixture.ProcessId}",
            apps.Replace(" ", "", StringComparison.Ordinal),
            StringComparison.Ordinal);
        var tree = await fixture.TreeAsync();
        Assert.Contains("counterText", tree.ToString(), StringComparison.Ordinal);
        Assert.True(
            await WaitForOffScreenAsync(fixture.ProcessId),
            "The --hidden sample window remained on-screen.");
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_Expose_Inspection_Style_And_Resource_Targets()
    {
        string[] required =
        [
            "incrementButton", "counterText", "editableText", "disabledButton", "commandButton", "commandStatus",
            "openDialogButton", "dialogStatus",
            "sampleToggle", "triStateToggle", "modeSwitch", "rangeSlider", "quantityBox",
            "choiceCombo", "singleList", "singleAlpha", "multiList", "multiRed", "multiBlue",
            "detailsExpander", "folderTree",
            "notesText", "suggestText", "editableCombo", "resourceScope", "styledStatus",
            "renderProbe", "sampleScroll", "scrollTail",
            "addObservedItemButton", "removeObservedItemButton", "changeObservedColorButton",
            "observedItems", "observationProbe", "swapContentButton", "openFlyoutButton",
            "openSecondWindowButton", "swappedContentHost",
        ];
        HashSet<string?> names = [];
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        do
        {
            var tree = await fixture.TreeAsync();
            names = NamedNodes(tree).Select(node => node.GetProperty("name").GetString()).ToHashSet();
            if (required.All(names.Contains)) { break; }
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);
        foreach (var name in required)
        {
            Assert.True(
                names.Contains(name),
                $"Missing sample node: {name}. Present names: {string.Join(", ", names.Order())}");
        }

        Assert.Contains("counterText", await Call("search", new() { ["name"] = "counterText" }),
            StringComparison.Ordinal);
        Assert.Contains("NumberBox", await Call("search", new() { ["type"] = "NumberBox" }),
            StringComparison.Ordinal);
        Assert.Contains("Search a country", await Call("search", new() { ["text"] = "Search a country" }),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Documents", await Call("search", new() { ["text"] = "Documents" }),
            StringComparison.Ordinal);
        Assert.Contains("Reports", await Call("search", new() { ["text"] = "Reports" }),
            StringComparison.Ordinal);

        var counter = await FindAsync("counterText");
        using var ancestorsDocument = JsonDocument.Parse(await Call("ancestors", Ref(counter)));
        var ancestorNames = ancestorsDocument.RootElement.GetProperty("ancestors").EnumerateArray()
            .Select(row => row.TryGetProperty("name", out var name) ? name.GetString() : null)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToArray();
        Assert.Contains("sampleScroll", ancestorNames);
        Assert.Contains("Root", ancestorNames);

        using var propsDocument = JsonDocument.Parse(await Call(
            "props", Ref(counter, new() { ["filter"] = "Text" })));
        var textProperty = Assert.Single(
            propsDocument.RootElement.GetProperty("properties").EnumerateArray(),
            row => row.GetProperty("name").GetString() == "Text");
        Assert.Equal("TextBlock", textProperty.GetProperty("ownerType").GetString());
        Assert.Equal("string", textProperty.GetProperty("value").GetProperty("kind").GetString());

        var status = await FindAsync("styledStatus");
        using var stylesDocument = JsonDocument.Parse(await Call("styles", Ref(status)));
        var styles = stylesDocument.RootElement;
        Assert.True(styles.GetProperty("degraded").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(styles.GetProperty("degradationReason").GetString()));
        var styleFrame = Assert.Single(styles.GetProperty("frames").EnumerateArray());
        var styleSetters = styleFrame.GetProperty("setters").EnumerateArray()
            .ToDictionary(row => row.GetProperty("property").GetString()!, row => row);
        Assert.Contains("Foreground", styleSetters.Keys);
        Assert.Contains("FontWeight", styleSetters.Keys);

        var resourceScope = await FindAsync("resourceScope");
        using var resourcesDocument = JsonDocument.Parse(await Call("resources", Ref(resourceScope)));
        var resources = resourcesDocument.RootElement.GetProperty("resources").EnumerateArray()
            .ToDictionary(row => row.GetProperty("key").GetString()!, row => row.Clone());
        AssertResource(resources, "LocalAccentBrush", "StackPanel", "#FFDC2626");
        AssertResource(resources, "SharedAccentBrush", "StackPanel", "#FF16A34A");
        AssertResource(resources, "WindowAccentBrush", "Grid", "#FF2563EB");
        AssertResource(resources, "MergedAccentBrush", "Application", "#FF0F766E");
        AssertResource(resources, "AppAccentBrush", "Application", "#FF7C3AED");
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_Execute_Every_Advertised_Action_Verb()
    {
        await ActionAsync("incrementButton", "invoke");
        Assert.Equal("1", await PropAsync("counterText", "Text"));

        await ActionAsync("triStateToggle", "toggle");
        Assert.Equal("true", await PropAsync("triStateToggle", "IsChecked"), ignoreCase: true);
        await ActionAsync("triStateToggle", "toggle");
        Assert.Equal("", await PropAsync("triStateToggle", "IsChecked"));

        await ActionAsync("editableText", "value", "changed through MCP");
        Assert.Equal("changed through MCP", await PropAsync("editableText", "Text"));

        await ActionAsync("rangeSlider", "rangeValue", "75");
        Assert.Equal("75", await PropAsync("rangeSlider", "Value"));

        await ActionAsync("choiceCombo", "expand");
        Assert.Equal("true", await PropAsync("choiceCombo", "IsDropDownOpen"), ignoreCase: true);
        var unsupportedMultiSelect = await TryActionAsync("choiceAlpha", "addToSelection");
        Assert.True(unsupportedMultiSelect.IsError, unsupportedMultiSelect.Text);
        Assert.Contains("cannot-execute", unsupportedMultiSelect.Text, StringComparison.OrdinalIgnoreCase);
        await ActionAsync("choiceCombo", "collapse");
        Assert.Equal("false", await PropAsync("choiceCombo", "IsDropDownOpen"), ignoreCase: true);

        await ActionAsync("singleAlpha", "select");
        Assert.Equal("true", await PropAsync("singleAlpha", "IsSelected"), ignoreCase: true);
        await ActionAsync("multiRed", "select");
        await ActionAsync("multiBlue", "addToSelection");
        Assert.Equal("true", await PropAsync("multiRed", "IsSelected"), ignoreCase: true);
        Assert.Equal("true", await PropAsync("multiBlue", "IsSelected"), ignoreCase: true);
        await ActionAsync("multiRed", "removeFromSelection");
        Assert.Equal("false", await PropAsync("multiRed", "IsSelected"), ignoreCase: true);
        Assert.Equal("true", await PropAsync("multiBlue", "IsSelected"), ignoreCase: true);

        await ActionAsync("detailsExpander", "expand");
        Assert.Equal("true", await PropAsync("detailsExpander", "IsExpanded"), ignoreCase: true);
        await ActionAsync("detailsExpander", "collapse");
        Assert.Equal("false", await PropAsync("detailsExpander", "IsExpanded"), ignoreCase: true);

        await ActionAsync("sampleScroll", "scroll", vertical: 80);
        Assert.NotEqual("0", await PropAsync("sampleScroll", "VerticalOffset"));

        await ActionAsync("commandButton", "command", commandProperty: "Command");
        Assert.Equal("ran:sample-42", await PropAsync("commandStatus", "Text"));

        var disabled = await TryActionAsync("disabledButton", "invoke");
        Assert.True(disabled.IsError, disabled.Text);
        Assert.Contains("cannot-execute", disabled.Text, StringComparison.OrdinalIgnoreCase);

        var invalidRange = await TryActionAsync("rangeSlider", "rangeValue", "101");
        Assert.True(invalidRange.IsError, invalidRange.Text);
        Assert.Contains("invalid-query", invalidRange.Text, StringComparison.OrdinalIgnoreCase);

        var unsupported = await TryActionAsync("renderProbe", "invoke");
        Assert.True(unsupported.IsError, unsupported.Text);
        Assert.Contains("cannot-execute", unsupported.Text, StringComparison.OrdinalIgnoreCase);

        var readOnly = await TryActionAsync("counterText", "value", "blocked");
        Assert.True(readOnly.IsError, readOnly.Text);
        Assert.Contains("cannot-execute", readOnly.Text, StringComparison.OrdinalIgnoreCase);
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_Write_Clear_And_Observe_A_Dependency_Property()
    {
        var before = await PropAsync("editableText", "Text");
        var written = await SetPropAsync(
            "editableText", "TextBox", "Text", "written through set-prop", observe: true);
        var textChange = Assert.Single(
            written.GetProperty("digest").GetProperty("propertyChanges").EnumerateArray(),
            change => string.Equals(
                change.GetProperty("property").GetString(), "Text", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("editableText", textChange.GetProperty("node").GetProperty("name").GetString());
        Assert.Equal(before, textChange.GetProperty("oldValue").GetString());
        Assert.Equal("written through set-prop", textChange.GetProperty("newValue").GetString());
        Assert.Equal("written through set-prop", await PropAsync("editableText", "Text"));

        _ = await SetPropAsync("editableText", "TextBox", "Text", unset: true);
        Assert.Equal("", await PropAsync("editableText", "Text"));

        var probe = await FindAsync("renderProbe");
        await AssertToolErrorAsync("set-prop", "not-settable", Ref(probe, new()
        {
            ["owner"] = "FrameworkElement",
            ["name"] = "ActualWidth",
            ["value"] = "42",
            ["valueKind"] = "number",
            ["settleMs"] = 0,
        }));
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_Expose_Structural_Render_Popup_And_Window_Observations()
    {
        var added = await ObservedActionAsync("addObservedItemButton", pixelHash: false);
        Assert.True(added.GetProperty("digest").GetProperty("nodesAddedTotal").GetInt32() > 0);

        var removed = await ObservedActionAsync("removeObservedItemButton", pixelHash: false);
        Assert.True(removed.GetProperty("digest").GetProperty("nodesRemovedTotal").GetInt32() > 0);

        await ActionAsync("sampleScroll", "scroll", vertical: 100);
        var rendered = await ObservedActionAsync("changeObservedColorButton", pixelHash: true);
        Assert.NotEmpty(rendered.GetProperty("digest").GetProperty("renderChanged").EnumerateArray());

        var swapped = await ObservedActionAsync("swapContentButton", pixelHash: false);
        var swapDigest = swapped.GetProperty("digest");
        Assert.True(swapDigest.GetProperty("nodesAddedTotal").GetInt32() > 0);
        Assert.True(swapDigest.GetProperty("nodesRemovedTotal").GetInt32() > 0);

        var popup = await ObservedActionAsync("openFlyoutButton", pixelHash: false);
        Assert.True(HasTopLevelChange(popup, "popup-opened"));
        _ = await FindAsync("sampleFlyoutContent");

        var window = await ObservedActionAsync("openSecondWindowButton", pixelHash: false);
        Assert.True(HasTopLevelChange(window, "window-shown"));
        _ = await FindAsync("secondaryRoot");
        Assert.Equal("secondary-ready", await PropAsync("secondaryStatus", "Text"));
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_Capture_The_Window_Element_And_Open_Popup_As_Png()
    {
        var root = await FindRootAsync("Root");
        var windowShot = await PngAsync(Ref(root));

        var probe = await FindAsync("renderProbe");
        var probeShot = await PngAsync(Ref(probe));

        _ = await ObservedActionAsync("openFlyoutButton", pixelHash: false);
        var popup = await FindAsync("sampleFlyoutContent");
        var popupShot = await PngAsync(Ref(popup));

        Assert.True(windowShot.Width > probeShot.Width && windowShot.Height > probeShot.Height);
        Assert.True(windowShot.Width > popupShot.Width && windowShot.Height > popupShot.Height);
        Assert.NotEqual((windowShot.Width, windowShot.Height), (probeShot.Width, probeShot.Height));
        Assert.NotEqual((windowShot.Width, windowShot.Height), (popupShot.Width, popupShot.Height));
        Assert.NotEqual(windowShot.Hash, probeShot.Hash);
        Assert.NotEqual(windowShot.Hash, popupShot.Hash);
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_RoundTrip_Text_And_Binary_Assets_With_Typed_Rejections()
    {
        using var assetsDocument = JsonDocument.Parse(await Call("assets"));
        var assets = assetsDocument.RootElement.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!)
            .ToArray();
        var textUri = Assert.Single(assets, uri => uri.EndsWith("fixture.txt", StringComparison.Ordinal));
        var binaryUri = Assert.Single(assets, uri => uri.EndsWith("fixture.bin", StringComparison.Ordinal));

        var textAsset = await fixture.Client.CallToolAsync(
            "open-asset", new Dictionary<string, object?> { ["uri"] = textUri });
        Assert.NotEqual(true, textAsset.IsError);
        Assert.Contains(
            textAsset.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>(),
            block => block.Text == File.ReadAllText(
                Path.Combine(WinUiProcessFixture.SampleSourceAssetsPath(), "fixture.txt")));

        var binaryAsset = await fixture.Client.CallToolAsync(
            "open-asset", new Dictionary<string, object?> { ["uri"] = binaryUri });
        Assert.NotEqual(true, binaryAsset.IsError);
        using var binaryDocument = JsonDocument.Parse(
            Assert.Single(binaryAsset.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>()).Text);
        Assert.Equal("application/octet-stream",
            binaryDocument.RootElement.GetProperty("contentType").GetString());
        Assert.Equal(
            new byte[] { 0x00, 0x01, 0x02, 0x03, 0xfc, 0xfd, 0xfe, 0xff },
            Convert.FromBase64String(binaryDocument.RootElement.GetProperty("data").GetString()!));

        await AssertToolErrorAsync("open-asset", "invalid-query", new()
        {
            ["uri"] = "xamlmcp-asset:///missing.txt",
        });
        await AssertToolErrorAsync("open-asset", "invalid-query", new()
        {
            ["uri"] = "xamlmcp-asset:///../fixture.txt",
        });
        await AssertToolErrorAsync("open-asset", "invalid-query", new()
        {
            ["uri"] = "file:///fixture.txt",
        });
        await AssertToolErrorAsync("open-asset", "too-large", new()
        {
            ["uri"] = binaryUri,
            ["maxBytes"] = 4,
        });
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_Report_Every_Advertised_Typed_Capability_Gap()
    {
        Assert.False(fixture.Capabilities.GetProperty("tools").GetProperty("input-raw").GetBoolean());

        await AssertToolErrorAsync("tree", "unsupported-capability", new() { ["scope"] = "logical" });
        await AssertToolErrorAsync("search", "unsupported-capability", new() { ["styleClass"] = "fixture" });

        var probe = await FindAsync("renderProbe");
        await AssertToolErrorAsync("pseudo-class", "unsupported-capability", Ref(probe, new()
        {
            ["name"] = ":checked",
            ["on"] = true,
            ["settleMs"] = 0,
        }));
        await AssertToolErrorAsync("input", "unsupported-capability", new()
        {
            ["kind"] = "key",
            ["key"] = "Enter",
            ["settleMs"] = 0,
        });
        await AssertToolErrorAsync("input", "unsupported-capability", new()
        {
            ["kind"] = "key",
            ["key"] = "Enter",
            ["mechanism"] = "raw",
            ["settleMs"] = 0,
        });
    }

    private Task<string> Call(string tool, Dictionary<string, object?>? arguments = null)
        => LiveWinUiMcpTests.CallText(fixture.Client, tool, arguments);

    private async Task<NodeTarget> FindAsync(string name, string? type = null)
    {
        var arguments = new Dictionary<string, object?> { ["name"] = name };
        if (type is not null)
        {
            arguments["type"] = type;
            arguments["typeMatch"] = "exact";
        }
        using var document = JsonDocument.Parse(await Call("search", arguments));
        var root = document.RootElement;
        var match = Assert.Single(root.GetProperty("matches").EnumerateArray());
        return new NodeTarget(root.GetProperty("snapshotId").GetInt64(), match.GetProperty("nodeId").GetInt32());
    }

    private async Task<NodeTarget> FindRootAsync(string name)
    {
        var tree = await fixture.TreeAsync();
        var match = Assert.Single(
            tree.GetProperty("roots").EnumerateArray(),
            root => root.TryGetProperty("name", out var rootName) && rootName.GetString() == name);
        return new NodeTarget(tree.GetProperty("snapshotId").GetInt64(), match.GetProperty("nodeId").GetInt32());
    }

    private async Task<string> PropAsync(string name, string property)
    {
        var target = await FindAsync(name);
        using var document = JsonDocument.Parse(await Call(
            "props", Ref(target, new() { ["filter"] = property })));
        foreach (var row in document.RootElement.GetProperty("properties").EnumerateArray())
        {
            if (row.GetProperty("name").GetString() == property)
            {
                return row.GetProperty("value").TryGetProperty("text", out var text)
                    ? text.GetString() ?? ""
                    : "";
            }
        }
        return "<missing>";
    }

    private async Task ActionAsync(
        string name,
        string pattern,
        string? args = null,
        double? vertical = null,
        string? commandProperty = null)
    {
        var target = await FindAsync(name);
        await Call("action", Ref(target, ActionArguments(pattern, args, vertical, commandProperty)));
    }

    private async Task<(bool IsError, string Text)> TryActionAsync(
        string name,
        string pattern,
        string? args = null)
    {
        var target = await FindAsync(name);
        var result = await fixture.Client.CallToolAsync(
            "action", Ref(target, ActionArguments(pattern, args, null, null)));
        var text = string.Join(
            "\n",
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));
        return (result.IsError == true, text);
    }

    private async Task<JsonElement> ObservedActionAsync(string name, bool pixelHash)
    {
        var target = await FindAsync(name);
        var arguments = Ref(target, ActionArguments("invoke", null, null, null));
        arguments["observe"] = true;
        arguments["settleMs"] = 100;
        arguments["pixelHash"] = pixelHash;
        using var document = JsonDocument.Parse(await Call("action", arguments));
        return document.RootElement.Clone();
    }

    private async Task<JsonElement> SetPropAsync(
        string name,
        string owner,
        string property,
        string value = "",
        bool unset = false,
        bool observe = false)
    {
        var target = await FindAsync(name);
        var arguments = Ref(target, new()
        {
            ["owner"] = owner,
            ["name"] = property,
            ["value"] = value,
            ["valueKind"] = "string",
            ["unset"] = unset,
            ["observe"] = observe,
            ["settleMs"] = 0,
        });
        using var document = JsonDocument.Parse(await Call("set-prop", arguments));
        return document.RootElement.Clone();
    }

    private static bool HasTopLevelChange(JsonElement result, string kind)
        => result.GetProperty("digest").GetProperty("topLevelChanges").EnumerateArray()
            .Any(change => change.GetProperty("kind").GetString() == kind);

    private async Task<PngCapture> PngAsync(Dictionary<string, object?> arguments)
    {
        var result = await fixture.Client.CallToolAsync("screenshot", arguments);
        Assert.NotEqual(true, result.IsError);
        var image = Assert.Single(
            result.Content.OfType<ModelContextProtocol.Protocol.ImageContentBlock>());
        Assert.Equal("image/png", image.MimeType);
        var bytes = image.DecodedData.ToArray();
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, bytes[..4]);
        return new PngCapture(
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)),
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)),
            Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static void AssertResource(
        IReadOnlyDictionary<string, JsonElement> resources,
        string key,
        string definedIn,
        string value)
    {
        Assert.True(resources.TryGetValue(key, out var row), $"Missing resource {key}.");
        Assert.Equal(definedIn, row.GetProperty("definedIn").GetString());
        Assert.Equal(value, row.GetProperty("value").GetProperty("text").GetString());
    }

    private async Task AssertToolErrorAsync(
        string tool,
        string code,
        Dictionary<string, object?> arguments)
    {
        var result = await fixture.Client.CallToolAsync(tool, arguments);
        Assert.True(result.IsError == true, $"{tool} unexpectedly succeeded.");
        var text = string.Join(
            "\n",
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));
        Assert.Contains(code, text, StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, object?> ActionArguments(
        string pattern,
        string? args,
        double? vertical,
        string? commandProperty)
    {
        var result = new Dictionary<string, object?>
        {
            ["pattern"] = pattern,
            ["observe"] = false,
            ["settleMs"] = 0,
        };
        if (args is not null) result["args"] = args;
        if (vertical is not null) result["scrollVertical"] = vertical;
        if (commandProperty is not null) result["commandProperty"] = commandProperty;
        return result;
    }

    private static Dictionary<string, object?> Ref(
        NodeTarget target,
        Dictionary<string, object?>? arguments = null)
    {
        arguments ??= [];
        arguments["snapshotId"] = target.SnapshotId;
        arguments["nodeId"] = target.NodeId;
        return arguments;
    }

    private static IEnumerable<JsonElement> NamedNodes(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var name) && !string.IsNullOrEmpty(name.GetString()))
            {
                yield return element;
            }
            foreach (var property in element.EnumerateObject())
            {
                foreach (var node in NamedNodes(property.Value))
                {
                    yield return node;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                foreach (var node in NamedNodes(child))
                {
                    yield return node;
                }
            }
        }
    }

    private sealed record NodeTarget(long SnapshotId, int NodeId);
    private sealed record PngCapture(int Width, int Height, string Hash);

    private static async Task<bool> WaitForOffScreenAsync(int processId)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            using var process = Process.GetProcessById(processId);
            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero
                && GetWindowRect(process.MainWindowHandle, out var bounds)
                && bounds.Left <= -30_000)
            {
                return true;
            }
            await Task.Delay(50);
        }
        return false;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out WindowBounds bounds);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowBounds
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
