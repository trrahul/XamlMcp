using Microsoft.Maui.Controls;
using XamlMcp.Maui.Styles;
using Xunit;

namespace XamlMcp.Maui.Tests.Styles;

public sealed class MauiVisualStateReaderTests
{
    [Fact]
    public void Reader_Should_Name_Group_And_State_And_Mark_Only_The_Current_State_Active()
    {
        var button = new Button();
        var normal = new VisualState { Name = "Normal" };
        normal.Setters.Add(new Setter { Property = VisualElement.OpacityProperty, Value = 1d });
        var disabled = new VisualState { Name = "Disabled" };
        disabled.Setters.Add(new Setter { Property = VisualElement.OpacityProperty, Value = 0.5d });
        var group = new VisualStateGroup { Name = "CommonStates" };
        group.States.Add(normal);
        group.States.Add(disabled);
        VisualStateManager.SetVisualStateGroups(button, new VisualStateGroupList { group });
        Assert.True(VisualStateManager.GoToState(button, "Disabled"));

        var frames = MauiVisualStateReader.Read(button);

        Assert.Collection(
            frames,
            frame => { Assert.Equal("CommonStates/Normal", frame.Selector); Assert.False(frame.IsActive); },
            frame => { Assert.Equal("CommonStates/Disabled", frame.Selector); Assert.True(frame.IsActive); });
        Assert.All(frames, frame => Assert.Equal("VisualState", frame.FrameType));
    }

    [Fact]
    public void Reader_Should_Return_No_Frames_When_No_Groups_Are_Attached()
        => Assert.Empty(MauiVisualStateReader.Read(new Button()));
}
