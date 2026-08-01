using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public class ResourceServiceTests
{
    [Fact]
    public async Task GetResources_On_A_Control_Should_Report_A_Window_Resource_With_Window_DefinedIn()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Resources["accent"] = new SolidColorBrush(Colors.Red);
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return resources;
        });

        var accent = Assert.Single(result.Resources, r => r.Key == "accent");
        Assert.Equal("Window", accent.DefinedIn);
        Assert.Equal(ValueKind.Brush, accent.Value.Kind);
    }

    [Fact]
    public async Task GetResources_When_A_Control_Redefines_A_Window_Resource_Should_Report_The_Nearest_Definition()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            button.Resources["accent"] = new SolidColorBrush(Colors.Blue);
            var window = new Window { Content = button };
            window.Resources["accent"] = new SolidColorBrush(Colors.Red);
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return resources;
        });

        // Nearest-wins shadowing (§ Controller resolutions): the button's own definition must
        // win over the window's same-key entry - only one row for "accent", defined by Button.
        var accent = Assert.Single(result.Resources, r => r.Key == "accent");
        Assert.Equal(nameof(Button), accent.DefinedIn);
    }

    [Fact]
    public async Task GetResources_Should_Include_Keys_From_MergedDictionaries()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                ["merged-key"] = "merged-value",
            });
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return resources;
        });

        var merged = Assert.Single(result.Resources, r => r.Key == "merged-key");
        Assert.Equal("Window", merged.DefinedIn);
        Assert.Equal("merged-value", merged.Value.Text);
    }

    [Fact]
    public async Task GetResources_Should_Cap_At_MaxResources_And_Report_Truncated()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            for (var i = 0; i < 5; i++)
            {
                window.Resources[$"key{i}"] = i;
            }

            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(new ResourcesRequest
            {
                Ref = new NodeRef(snapshotId, nodeId),
                MaxResources = 2,
            });
            window.Close();
            return resources;
        });

        Assert.True(result.Truncated);
        Assert.Equal(2, result.Resources.Count);
    }

    [Fact]
    public async Task GetResources_With_Nonpositive_MaxResources_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);
        Button? retainedButton = null;

        var nodeRef = await HeadlessFixture.Dispatch(() =>
        {
            retainedButton = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(retainedButton);
            return new NodeRef(snapshotId, nodeId);
        });

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(() =>
            service.GetResources(new ResourcesRequest { Ref = nodeRef, MaxResources = 0 })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
        GC.KeepAlive(retainedButton);
    }

    [Fact]
    public async Task GetResources_With_A_Stale_Ref_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var staleRef = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return new NodeRef(snapshotId, nodeId);
        });

        // The current plus previous three snapshots are retained; four fresh snapshots evict staleRef.
        await HeadlessFixture.Dispatch(() =>
        {
            for (var index = 0; index < 4; index++) registry.BeginSnapshot();
            return 0;
        });

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(() =>
            service.GetResources(new ResourcesRequest { Ref = staleRef })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }

    [Fact]
    public async Task GetResources_With_Null_Ref_Should_Return_Application_Scope_Without_Throwing()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        // App resources are process-global in the shared headless session, so this asserts
        // shape only - not exact contents (design brief, Task 5 steps).
        var result = await HeadlessFixture.Dispatch(
            () => service.GetResources(new ResourcesRequest { Ref = null }));

        Assert.NotNull(result.Resources);
        Assert.All(result.Resources, r => Assert.Equal("Application", r.DefinedIn));
    }

    [Fact]
    public async Task GetResources_At_App_Scope_Should_Resolve_ThemeDictionaries_Value_Under_Non_Default_ActualThemeVariant()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        // App resources are process-global in the shared headless session (see the null-Ref test
        // above), so the RequestedThemeVariant flip and the ThemeDictionaries entry are both
        // undone before this synchronous dispatched job returns - no other test's dispatched work
        // can interleave inside it, so this is safe against the shared Application.Current state.
        var (before, resolved) = await HeadlessFixture.Dispatch(() =>
        {
            var application = Application.Current!;
            var originalVariant = application.RequestedThemeVariant;
            const string key = "resource-service-app-scope-dark-only";

            application.RequestedThemeVariant = ThemeVariant.Dark;
            application.Resources.ThemeDictionaries[ThemeVariant.Dark] = new ResourceDictionary
            {
                [key] = "dark-value",
            };

            try
            {
                var beforeFix = application.ActualThemeVariant;
                var resources = service.GetResources(new ResourcesRequest { Ref = null });
                var row = Assert.Single(resources.Resources, r => r.Key == key);
                return (beforeFix, row.Value);
            }
            finally
            {
                application.Resources.ThemeDictionaries.Remove(ThemeVariant.Dark);
                application.RequestedThemeVariant = originalVariant;
            }
        });

        Assert.Equal(ThemeVariant.Dark, before);
        // Verified consequence (finding 1): app scope passed lookupVariant: null, so a
        // ThemeDictionaries-only key enumerated but resolved as ValueKind.Null instead of its
        // real value.
        Assert.Equal(ValueKind.String, resolved.Kind);
        Assert.Equal("dark-value", resolved.Text);
    }

    [Fact]
    public async Task GetResources_Should_Include_Keys_From_A_Style_In_The_Hosts_Styles_Collection()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window
            {
                Content = button,
                Styles =
                {
                    new Style(x => x.OfType<Button>())
                    {
                        Resources = { ["style-key"] = "style-value" },
                    },
                },
            };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return resources;
        });

        // Finding 2(a): a Style's own Resources dictionary (Avalonia.Styling.StyleBase.Resources)
        // was never enumerated - only the host's own Resources/MergedDictionaries were.
        var row = Assert.Single(result.Resources, r => r.Key == "style-key");
        Assert.Equal("style-value", row.Value.Text);
        Assert.Equal(nameof(Window), row.DefinedIn);
    }

    [Fact]
    public async Task GetResources_Should_Surface_A_Key_Declared_Only_Under_ThemeVariant_Default_Even_When_ActualThemeVariant_Is_Dark()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button, RequestedThemeVariant = ThemeVariant.Dark };
            window.Resources.ThemeDictionaries[ThemeVariant.Default] = new ResourceDictionary
            {
                ["default-only-key"] = "default-value",
            };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            var actualVariant = window.ActualThemeVariant;
            window.Close();
            return (resources, actualVariant);
        });

        // Finding 2(b): Avalonia's own resource lookup falls back to ThemeVariant.Default when the
        // host's ActualThemeVariant has no entry of its own - getResources' enumeration must match,
        // or a Default-only key silently disappears under any non-Default variant.
        Assert.Equal(ThemeVariant.Dark, result.actualVariant);
        var row = Assert.Single(result.resources.Resources, r => r.Key == "default-only-key");
        Assert.Equal("default-value", row.Value.Text);
    }

    [Fact]
    public async Task GetResources_With_A_Stale_Ref_And_Nonpositive_MaxResources_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var staleRef = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return new NodeRef(snapshotId, nodeId);
        });

        // The current plus previous three snapshots are retained; four fresh snapshots evict staleRef.
        await HeadlessFixture.Dispatch(() =>
        {
            for (var index = 0; index < 4; index++) registry.BeginSnapshot();
            return 0;
        });

        // Order proof: staleness (Ref present) must be checked before MaxResources, so a request
        // that is invalid on both counts still reports StaleSnapshot, not InvalidQuery.
        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(() =>
            service.GetResources(new ResourcesRequest { Ref = staleRef, MaxResources = 0 })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }
}
