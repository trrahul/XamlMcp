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
            var status = Target(snapshot, RequireNodeId(tree, "statusLabel"));
            var entry = Target(snapshot, RequireNodeId(tree, "nameEntry"));
            var button = Target(snapshot, RequireNodeId(tree, "runButton"));
            var toggle = Target(snapshot, RequireNodeId(tree, "toggleCheck"));
            var slider = Target(snapshot, RequireNodeId(tree, "rangeSlider"));
            var picker = Target(snapshot, RequireNodeId(tree, "expandPicker"));
            var scroll = Target(snapshot, RequireNodeId(tree, "fixtureScroll"));
            var mutation = Target(snapshot, RequireNodeId(tree, "mutationButton"));
            var transient = Target(snapshot, RequireNodeId(tree, "transientButton"));
            var marker = Target(snapshot, RequireNodeId(tree, "renderMarker"));

            Assert.NotEmpty((await fixture.CallResultAsync(
                    "getAncestors", new TargetRequest { Target = entry }))
                .GetProperty("ancestors").EnumerateArray());
            var styles = await fixture.CallResultAsync(
                "getStyles", new TargetRequest { Target = status });
            Assert.True(styles.GetProperty("degraded").GetBoolean());
            Assert.Contains(styles.GetProperty("frames").EnumerateArray(), frame =>
                frame.GetProperty("frameType").GetString() == "StyleClass");
            Assert.Contains(styles.GetProperty("frames").EnumerateArray(), frame =>
                frame.GetProperty("frameType").GetString() == "VisualState");
            var resources = await fixture.CallResultAsync("getResources",
                new ResourcesRequest { Target = status });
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
                    "screenshot", new ScreenshotRequest { Target = marker }));
                await AssertError(
                    "screenshot", new ScreenshotRequest { MaxBytes = 1 }, "too-large");
            }
            else
            {
                await AssertError(
                    "screenshot", new ScreenshotRequest(), "unsupported-capability");
                await AssertError(
                    "screenshot", new ScreenshotRequest { Target = marker },
                    "unsupported-capability");
            }

            var propertyObservation = await fixture.CallResultAsync("setProp", new SetPropRequest
            {
                Target = status,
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
                Target = status,
                Name = "TextColor",
                Value = new ValueDto(ValueKind.Color, "#FFFF0000", null, null, false),
                Observe = new ObserveOptionsDto
                {
                    SettleMs = 100,
                    PixelHash = screenshotExpected,
                },
            });
            var renderDigest = renderObservation.GetProperty("digest");
            if (screenshotExpected)
            {
                Assert.NotEmpty(renderDigest.GetProperty("renderChanged").EnumerateArray());
            }
            else
            {
                Assert.False(renderDigest.TryGetProperty("renderChanged", out _));
            }

            var click = await fixture.CallResultAsync("input", new InputRequest
            {
                Target = button,
                Kind = "click",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("routed", click.GetProperty("mechanism").GetString());
            Assert.Equal("runButton", click.GetProperty("targetName").GetString());
            Assert.Equal("Ran: from-android", await PropertyText(status, "Text"));

            var move = await fixture.CallResultAsync("input", new InputRequest
            {
                Target = button,
                Kind = "move",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("runButton", move.GetProperty("targetName").GetString());
            var wheel = await fixture.CallResultAsync("input", new InputRequest
            {
                Target = scroll,
                Kind = "wheel",
                DeltaY = -1,
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("fixtureScroll", wheel.GetProperty("targetName").GetString());

            await fixture.CallResultAsync("input", new InputRequest
            {
                Target = entry,
                Kind = "click",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Target = entry,
                Pattern = "value",
                Args = new ValueDto(ValueKind.String, "android-input", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            var key = await fixture.CallResultAsync("input", new InputRequest
            {
                Target = entry,
                Kind = "key",
                Key = "home",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("nameEntry", key.GetProperty("targetName").GetString());
            var typed = await fixture.CallResultAsync("input", new InputRequest
            {
                Target = entry,
                Kind = "type",
                Text = "!",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("nameEntry", typed.GetProperty("targetName").GetString());
            Assert.Equal("!android-input", await PropertyText(entry, "Text"));

            await AssertError("invokeAction", new ActionRequest
            {
                Target = button,
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "cannot-execute");

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Target = button,
                Pattern = "command",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("Ran: from-android", await PropertyText(status, "Text"));

            await AssertError("invokeAction", new ActionRequest
            {
                Target = toggle,
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "cannot-execute");

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Target = slider,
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
                Target = entry,
                Pattern = "value",
                Args = new ValueDto(ValueKind.String, "android-live", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("android-live", await PropertyText(entry, "Text"));

            await AssertError("invokeAction", new ActionRequest
            {
                Target = scroll,
                Pattern = "scroll",
                ScrollVertical = 0,
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "unsupported-capability");

            await AssertError("invokeAction", new ActionRequest
            {
                Target = picker,
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "cannot-execute");

            var transientObservation = await fixture.CallResultAsync(
                "invokeAction", new ActionRequest
                {
                    Target = transient,
                    Pattern = "command",
                    Observe = new ObserveOptionsDto { SettleMs = 100 },
                });
            Assert.True(transientObservation.GetProperty("digest")
                .GetProperty("topLevelChangesTotal").GetInt32() > 0);

            var structuralObservation = await fixture.CallResultAsync(
                "invokeAction", new ActionRequest
                {
                    Target = mutation,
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
            entry = Target(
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
                Target = entry,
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

    private async Task<string?> PropertyText(TargetDto target, string name)
        => (await fixture.CallResultAsync("getProps", new PropsRequest
            {
                Target = target,
                Filter = name,
            })).GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("value").GetProperty("text").GetString();

    private async Task<string[]> Patterns(TargetDto target)
        => (await fixture.CallResultAsync("getProps", new PropsRequest { Target = target }))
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

    private static TargetDto Target(long snapshot, int node)
        => new() { SnapshotId = snapshot, NodeId = node };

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
