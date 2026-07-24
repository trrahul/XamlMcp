using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(AndroidLiveCollection.Name)]
public sealed class LiveMauiAndroidCapabilityTests(AndroidAdbFixture fixture)
{
    [AndroidLiveFact]
    public async Task Emulator_Should_Exercise_Android_Capabilities_And_Typed_Rejections()
    {
        await fixture.ConnectAsync();
        try
        {
            var capabilities = await fixture.CallResultAsync("getCapabilities");
            var tools = capabilities.GetProperty("tools");
            var screenshotExpected = AndroidScreenshotExpectation.Current;
            Assert.Equal(screenshotExpected, tools.GetProperty("screenshot").GetBoolean());
            foreach (var capability in new[]
            {
                "tree", "search", "ancestors", "props", "set-prop", "styles", "resources",
                "input", "input-routed", "action", "assets", "open-asset", "observe",
                "search.styleClass",
            })
            {
                Assert.True(tools.GetProperty(capability).GetBoolean(), capability);
            }
            foreach (var capability in new[]
            {
                "input-raw", "pseudo-class", "search.pseudoClass", "props.complete",
            })
            {
                Assert.False(tools.GetProperty(capability).GetBoolean(), capability);
            }

            Assert.Single((await fixture.CallResultAsync(
                "search", new SearchRequest { Name = "nameEntry" }))
                .GetProperty("matches").EnumerateArray());
            Assert.Single((await fixture.CallResultAsync(
                "search", new SearchRequest { StyleClass = "fixtureClass" }))
                .GetProperty("matches").EnumerateArray());
            var tree = await fixture.CallResultAsync(
                "getTree", new TreeRequest { Scope = "logical" });
            var snapshot = tree.GetProperty("snapshotId").GetInt64();
            var status = Ref(snapshot, RequireNodeId(tree, "statusLabel"));
            var entry = Ref(snapshot, RequireNodeId(tree, "nameEntry"));
            var button = Ref(snapshot, RequireNodeId(tree, "runButton"));
            var toggle = Ref(snapshot, RequireNodeId(tree, "toggleCheck"));
            var slider = Ref(snapshot, RequireNodeId(tree, "rangeSlider"));
            var picker = Ref(snapshot, RequireNodeId(tree, "expandPicker"));
            var scroll = Ref(snapshot, RequireNodeId(tree, "fixtureScroll"));
            var mutation = Ref(snapshot, RequireNodeId(tree, "mutationButton"));
            var transient = Ref(snapshot, RequireNodeId(tree, "transientButton"));
            var marker = Ref(snapshot, RequireNodeId(tree, "renderMarker"));

            Assert.NotEmpty((await fixture.CallResultAsync("getAncestors", entry))
                .GetProperty("ancestors").EnumerateArray());
            var styles = await fixture.CallResultAsync("getStyles", status);
            Assert.True(styles.GetProperty("degraded").GetBoolean());
            Assert.Contains(styles.GetProperty("frames").EnumerateArray(), frame =>
                frame.GetProperty("frameType").GetString() == "StyleClass");
            Assert.Contains(styles.GetProperty("frames").EnumerateArray(), frame =>
                frame.GetProperty("frameType").GetString() == "VisualState");
            var resources = await fixture.CallResultAsync("getResources",
                new ResourcesRequest { Ref = status });
            Assert.Contains(resources.GetProperty("resources").EnumerateArray(), row =>
                row.GetProperty("key").GetString() == "FixturePadding");
            Assert.Contains(resources.GetProperty("resources").EnumerateArray(), row =>
                row.GetProperty("key").GetString() == "AppAccentColor");

            Assert.DoesNotContain("invoke", await Patterns(button));
            Assert.Contains("command", await Patterns(button));
            Assert.DoesNotContain("invoke", await Patterns(toggle));
            Assert.Contains("value", await Patterns(entry));
            Assert.Contains("rangeValue", await Patterns(slider));
            Assert.DoesNotContain("scroll", await Patterns(scroll));
            Assert.DoesNotContain("invoke", await Patterns(picker));

            if (screenshotExpected)
            {
                AssertPng(await fixture.CallResultAsync(
                    "screenshot", new ScreenshotRequest()));
                AssertPng(await fixture.CallResultAsync(
                    "screenshot", new ScreenshotRequest { Ref = marker }));
                await AssertError(
                    "screenshot", new ScreenshotRequest { MaxBytes = 1 }, "too-large");
            }
            else
            {
                await AssertError(
                    "screenshot", new ScreenshotRequest(), "unsupported-capability");
                await AssertError(
                    "screenshot", new ScreenshotRequest { Ref = marker },
                    "unsupported-capability");
            }

            var propertyObservation = await fixture.CallResultAsync("setProp", new SetPropRequest
            {
                Ref = status,
                Name = "Text",
                Value = new ValueDto(ValueKind.String, "Observed", null, null, false),
                Observe = new ObserveOptionsDto
                {
                    SettleMs = 0,
                },
            });
            Assert.True(propertyObservation.GetProperty("digest")
                .GetProperty("propertyChangesTotal").GetInt32() > 0);

            var renderObservation = await fixture.CallResultAsync("setProp", new SetPropRequest
            {
                Ref = status,
                Name = "TextColor",
                Value = new ValueDto(ValueKind.Color, "#FFFF0000", null, null, false),
                Observe = new ObserveOptionsDto
                {
                    SettleMs = 100,
                    PixelHash = true,
                },
            });
            Assert.NotEmpty(renderObservation.GetProperty("digest")
                .GetProperty("renderChanged").EnumerateArray());

            var click = await fixture.CallResultAsync("input", new InputRequest
            {
                Ref = button,
                Kind = "click",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("routed", click.GetProperty("mechanism").GetString());
            Assert.Equal("runButton", click.GetProperty("targetName").GetString());
            Assert.Equal("Ran: from-android", await PropertyText(status, "Text"));

            var move = await fixture.CallResultAsync("input", new InputRequest
            {
                Ref = button,
                Kind = "move",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("runButton", move.GetProperty("targetName").GetString());
            var wheel = await fixture.CallResultAsync("input", new InputRequest
            {
                Ref = scroll,
                Kind = "wheel",
                DeltaY = -1,
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("fixtureScroll", wheel.GetProperty("targetName").GetString());

            await fixture.CallResultAsync("input", new InputRequest
            {
                Ref = entry,
                Kind = "click",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = entry,
                Pattern = "value",
                Args = new ValueDto(ValueKind.String, "android-input", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            var key = await fixture.CallResultAsync("input", new InputRequest
            {
                Ref = entry,
                Kind = "key",
                Key = "home",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("nameEntry", key.GetProperty("targetName").GetString());
            var typed = await fixture.CallResultAsync("input", new InputRequest
            {
                Ref = entry,
                Kind = "type",
                Text = "!",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("nameEntry", typed.GetProperty("targetName").GetString());
            Assert.Equal("!android-input", await PropertyText(entry, "Text"));

            await AssertError("invokeAction", new ActionRequest
            {
                Ref = button,
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "cannot-execute");

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = button,
                Pattern = "command",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("Ran: from-android", await PropertyText(status, "Text"));

            await AssertError("invokeAction", new ActionRequest
            {
                Ref = toggle,
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "cannot-execute");

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = slider,
                Pattern = "rangeValue",
                Args = new ValueDto(ValueKind.String, "7", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.InRange(double.Parse(
                    (await PropertyText(slider, "Value"))!,
                    System.Globalization.CultureInfo.InvariantCulture),
                6.999,
                7.001);

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = entry,
                Pattern = "value",
                Args = new ValueDto(ValueKind.String, "android-live", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("android-live", await PropertyText(entry, "Text"));

            await AssertError("invokeAction", new ActionRequest
            {
                Ref = scroll,
                Pattern = "scroll",
                ScrollVertical = 0,
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "unsupported-capability");

            await AssertError("invokeAction", new ActionRequest
            {
                Ref = picker,
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "cannot-execute");
            await fixture.CallResultAsync("input", new InputRequest
            {
                Kind = "key",
                Key = "escape",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });

            var transientObservation = await fixture.CallResultAsync(
                "invokeAction", new ActionRequest
                {
                    Ref = transient,
                    Pattern = "command",
                    Observe = new ObserveOptionsDto { SettleMs = 100 },
                });
            Assert.True(transientObservation.GetProperty("digest")
                .GetProperty("topLevelChangesTotal").GetInt32() > 0);

            var structuralObservation = await fixture.CallResultAsync(
                "invokeAction", new ActionRequest
                {
                    Ref = mutation,
                    Pattern = "command",
                    Observe = new ObserveOptionsDto
                    {
                        SettleMs = 0,
                        Snapshot = "window",
                    },
                });
            Assert.True(structuralObservation.GetProperty("digest")
                .GetProperty("nodesAddedTotal").GetInt32() > 0);
            Assert.Equal("dynamicChild", FindName(
                structuralObservation.GetProperty("snapshot")));
            var currentTree = structuralObservation.GetProperty("snapshot").GetProperty("tree");
            entry = Ref(
                currentTree.GetProperty("snapshotId").GetInt64(),
                RequireNodeId(currentTree, "nameEntry"));

            var assets = await fixture.CallResultAsync("getAssets");
            var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
                .Select(value => value.GetString()!), value =>
                    value.EndsWith("xamlmcp-fixture.txt", StringComparison.Ordinal));
            var asset = await fixture.CallResultAsync(
                "openAsset", new OpenAssetRequest { Uri = assetUri });
            Assert.Equal("XamlMcp MAUI Android packaged asset fixture.",
                Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).Trim());
            await AssertError("openAsset", new OpenAssetRequest
            {
                Uri = assetUri,
                MaxBytes = 1,
            }, "too-large");
            await AssertError("openAsset", new OpenAssetRequest
            {
                Uri = "maui-asset:///missing.txt",
            }, "invalid-query");
            await AssertError("openAsset", new OpenAssetRequest
            {
                Uri = "maui-asset:///../xamlmcp-fixture.txt",
            }, "invalid-query");

            await AssertError("input", new InputRequest
            {
                Ref = entry,
                Kind = "click",
                Mechanism = "raw",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "unsupported-capability");
            await AssertError("getTree", new TreeRequest { Scope = "native" },
                "unsupported-capability");
            await AssertError("search", new SearchRequest { PseudoClass = ":pressed" },
                "unsupported-capability");
        }
        finally
        {
            await fixture.DisconnectAsync();
        }
    }

    private async Task<string?> PropertyText(NodeRef reference, string name)
        => (await fixture.CallResultAsync("getProps", new PropsRequest
            {
                Ref = reference,
                Filter = name,
            })).GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("value").GetProperty("text").GetString();

    private async Task<string[]> Patterns(NodeRef reference)
        => (await fixture.CallResultAsync("getProps", new PropsRequest { Ref = reference }))
            .GetProperty("patterns").EnumerateArray()
            .Select(value => value.GetString()!)
            .ToArray();

    private async Task AssertError(string method, object parameters, string code)
    {
        var error = await fixture.CallErrorAsync(method, parameters);
        Assert.Contains(code, error.ToString(), StringComparison.Ordinal);
    }

    private static void AssertPng(JsonElement image)
    {
        Assert.Equal("png", image.GetProperty("format").GetString());
        Assert.True(image.GetProperty("pixelWidth").GetInt32() > 0);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 },
            image.GetProperty("data").GetBytesFromBase64()[..4]);
    }

    private static NodeRef Ref(long snapshot, int node) => new(snapshot, node);

    private static string? FindName(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("name", out var name)
                && name.GetString() == "dynamicChild")
            {
                return name.GetString();
            }
            foreach (var property in value.EnumerateObject())
            {
                if (FindName(property.Value) is { } found) { return found; }
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in value.EnumerateArray())
            {
                if (FindName(child) is { } found) { return found; }
            }
        }
        return null;
    }

    internal static int RequireNodeId(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var nodeName)
                && nodeName.GetString() == name
                && element.TryGetProperty("nodeId", out var nodeId))
            {
                return nodeId.GetInt32();
            }
            foreach (var property in element.EnumerateObject())
            {
                try { return RequireNodeId(property.Value, name); }
                catch (InvalidOperationException) { }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                try { return RequireNodeId(child, name); }
                catch (InvalidOperationException) { }
            }
        }
        throw new InvalidOperationException($"Node '{name}' was not found.");
    }
}
