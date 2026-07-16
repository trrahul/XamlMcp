using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Agent.Values;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Values;

public class SetPropTests
{
    // A second attached property literally named "Row", registered on a distinct owner from
    // Grid, so a Button resolves two DISTINCT AvaloniaProperty instances named "Row" - genuine
    // ambiguity (as opposed to the same property surfacing twice via AddOwner, which dedupes).
    private sealed class DuplicateRowOwner
    {
        public static readonly AttachedProperty<int> RowProperty =
            AvaloniaProperty.RegisterAttached<DuplicateRowOwner, Control, int>("Row");
    }

    private static NodeRef Snapshot(NodeRegistry registry, AvaloniaObject node)
    {
        var snapshotId = registry.BeginSnapshot();
        var nodeId = registry.Record(node);
        return new NodeRef(snapshotId, nodeId);
    }

    [Fact]
    public async Task SetProp_Numeric_Text_Should_Set_Local_Value_And_Report_Effective_Value_And_Priority()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            var response = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "125.5", "Double", null, false),
            });

            window.Close();
            return response;
        });

        Assert.Equal("125.5", result.EffectiveValue.Text);
        Assert.Equal("LocalValue", result.NewPriority);
    }

    [Fact]
    public async Task SetProp_Enum_Text_Should_Parse_Case_Insensitively()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            var response = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "HorizontalAlignment",
                Value = new ValueDto(ValueKind.Enum, "center", "HorizontalAlignment", null, false),
            });

            window.Close();
            return (response, button.HorizontalAlignment);
        });

        Assert.Equal("Center", result.response.EffectiveValue.Text);
        Assert.Equal(HorizontalAlignment.Center, result.HorizontalAlignment);
        Assert.Equal("LocalValue", result.response.NewPriority);
    }

    [Fact]
    public async Task SetProp_Color_Hex_Text_Should_Set_Solid_Brush()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            var response = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Background",
                Value = new ValueDto(ValueKind.String, "#FF112233", "IBrush", null, false),
            });

            window.Close();
            return (response, button.Background);
        });

        Assert.Equal(ValueKind.Brush, result.response.EffectiveValue.Kind);
        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(result.Background);
        Assert.Equal(Color.FromArgb(0xFF, 0x11, 0x22, 0x33), solid.Color);
        Assert.Equal("LocalValue", result.response.NewPriority);
    }

    [Fact]
    public async Task SetProp_Unset_Should_Clear_Local_Value_And_Restore_Styled_Value()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var (styledPriority, localPriority, clearResponse, backgroundAfterClear) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window
            {
                Content = button,
                Styles =
                {
                    new Style(x => x.OfType<Button>())
                    {
                        Setters = { new Setter(Button.BackgroundProperty, Brushes.Green) },
                    },
                },
            };
            window.Show();

            var nodeRef = Snapshot(registry, button);

            var styled = service.GetProps(new PropsRequest { Ref = nodeRef })
                .Properties.Single(p => p.Name == "Background");

            service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Background",
                Value = new ValueDto(ValueKind.String, "#FF112233", "IBrush", null, false),
            });

            var local = service.GetProps(new PropsRequest { Ref = nodeRef })
                .Properties.Single(p => p.Name == "Background");

            var clear = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Background",
                Value = new ValueDto(ValueKind.Unset, null, null, null, false),
            });

            var background = button.Background;
            window.Close();
            return (styled.Priority, local.Priority, clear, background);
        });

        Assert.NotEqual("LocalValue", styledPriority);
        Assert.Equal("LocalValue", localPriority);

        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(backgroundAfterClear);
        Assert.Equal(Colors.Green, solid.Color);
        Assert.Equal(ValueKind.Brush, clearResponse.EffectiveValue.Kind);
        Assert.NotEqual("LocalValue", clearResponse.NewPriority);
    }

    [Fact]
    public async Task SetProp_Ambiguous_Name_Without_Owner_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        // Touch the static field so the attached property registers before we query it.
        _ = DuplicateRowOwner.RowProperty;

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            // Force Grid's static ctor (and thus Grid.RowProperty's registration in
            // AvaloniaPropertyRegistry) deterministically - without this, "Row" resolves to
            // only DuplicateRowOwner.RowProperty when this test runs in isolation, and the
            // ambiguity this test targets never arises.
            _ = Grid.RowProperty;

            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            try
            {
                service.SetProp(new SetPropRequest
                {
                    Ref = nodeRef,
                    Name = "Row",
                    Value = new ValueDto(ValueKind.Number, "1", "Int32", null, false),
                });
                return (InspectorRpcException?)null;
            }
            catch (InspectorRpcException caught)
            {
                return caught;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.NotNull(ex);
        Assert.Equal(InspectorErrorCode.InvalidQuery, ex!.Code);
        Assert.Contains("Grid", ex.Message);
        Assert.Contains(nameof(DuplicateRowOwner), ex.Message);
    }

    [Fact]
    public async Task SetProp_Ambiguous_Name_With_Owner_Should_Disambiguate()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        _ = DuplicateRowOwner.RowProperty;

        var result = await HeadlessFixture.Dispatch(() =>
        {
            // Force Grid's static ctor (and thus Grid.RowProperty's registration in
            // AvaloniaPropertyRegistry) deterministically - see comment in
            // SetProp_Ambiguous_Name_Without_Owner_Should_Throw_InvalidQuery.
            _ = Grid.RowProperty;

            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            var response = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Owner = nameof(Grid),
                Name = "Row",
                Value = new ValueDto(ValueKind.Number, "2", "Int32", null, false),
            });

            window.Close();
            return (response, Grid.GetRow(button));
        });

        Assert.Equal(2, result.Item2);
        Assert.Equal("2", result.response.EffectiveValue.Text);
    }

    [Fact]
    public async Task SetProp_Unknown_Name_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            try
            {
                service.SetProp(new SetPropRequest
                {
                    Ref = nodeRef,
                    Name = "NoSuchProperty",
                    Value = new ValueDto(ValueKind.String, "x", "String", null, false),
                });
                return (InspectorRpcException?)null;
            }
            catch (InspectorRpcException caught)
            {
                return caught;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.NotNull(ex);
        Assert.Equal(InspectorErrorCode.InvalidQuery, ex!.Code);
        Assert.Contains("NoSuchProperty", ex.Message);
    }

    [Fact]
    public async Task SetProp_ReadOnly_Property_Should_Throw_NotSettable()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            try
            {
                // Visual.BoundsProperty is a direct property registered with a getter only -
                // AvaloniaProperty.IsReadOnly is true for it (verified fact, Visual.cs).
                service.SetProp(new SetPropRequest
                {
                    Ref = nodeRef,
                    Name = "Bounds",
                    Value = new ValueDto(ValueKind.String, "0,0,10,10", "Rect", null, false),
                });
                return (InspectorRpcException?)null;
            }
            catch (InspectorRpcException caught)
            {
                return caught;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.NotNull(ex);
        Assert.Equal(InspectorErrorCode.NotSettable, ex!.Code);
        Assert.Contains("Bounds", ex.Message);
    }

    [Fact]
    public async Task SetProp_Invalid_Text_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            try
            {
                service.SetProp(new SetPropRequest
                {
                    Ref = nodeRef,
                    Name = "Width",
                    Value = new ValueDto(ValueKind.String, "not-a-number", "Double", null, false),
                });
                return (InspectorRpcException?)null;
            }
            catch (InspectorRpcException caught)
            {
                return caught;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.NotNull(ex);
        Assert.Equal(InspectorErrorCode.InvalidQuery, ex!.Code);
    }

    [Fact]
    public async Task SetProp_Value_That_Fails_Avalonia_Validation_Should_Throw_InvalidQuery_Not_An_Internal_Error()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            try
            {
                // Width converts cleanly (a valid double), but Layoutable.WidthProperty's validate
                // callback rejects negative values - AvaloniaObject.SetValue throws ArgumentException
                // for it (verified fact: _reference/*/src/Avalonia.Base/Layout/Layoutable.cs
                // ValidateDimension/ValidateMinimumDimension, and ValueStore.SetValue's
                // ValidateValue check). This is a genuine post-conversion mutation failure, not a
                // conversion failure.
                service.SetProp(new SetPropRequest
                {
                    Ref = nodeRef,
                    Name = "Width",
                    Value = new ValueDto(ValueKind.Number, "-5", "Double", null, false),
                });
                return (InspectorRpcException?)null;
            }
            catch (InspectorRpcException caught)
            {
                return caught;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.NotNull(ex);
        Assert.Equal(InspectorErrorCode.InvalidQuery, ex!.Code);
        Assert.Contains("Width", ex.Message);
    }

    [Fact]
    public async Task SetProp_Binding_Kind_Should_Throw_NotSettable()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Show();

            var nodeRef = Snapshot(registry, button);
            try
            {
                service.SetProp(new SetPropRequest
                {
                    Ref = nodeRef,
                    Name = "Content",
                    Value = new ValueDto(ValueKind.Binding, null, "Binding", "Binding", false),
                });
                return (InspectorRpcException?)null;
            }
            catch (InspectorRpcException caught)
            {
                return caught;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.NotNull(ex);
        Assert.Equal(InspectorErrorCode.NotSettable, ex!.Code);
    }
}
