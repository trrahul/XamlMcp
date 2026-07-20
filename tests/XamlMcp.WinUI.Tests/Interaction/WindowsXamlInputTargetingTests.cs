using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using XamlMcp.Protocol;
using XamlMcp.Windows.Xaml;
using Xunit;

namespace XamlMcp.WinUI.Tests.Interaction;

public sealed class WindowsXamlInputTargetingTests
{
    [Theory]
    [InlineData("key")]
    [InlineData("type")]
    public async Task FocusKeyboardTarget_Should_Accept_A_Focused_Template_Descendant(string kind)
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var child = new Button { Content = "child" };
            var target = new ContentControl
            {
                IsTabStop = true,
                Content = child,
                Width = 100,
                Height = 30,
            };
            root.Children.Add(target);
            try
            {
                root.UpdateLayout();
                target.GettingFocus += (_, args) => args.TrySetNewFocusedElement(child);
                child.Focus(FocusState.Programmatic);
                var request = new InputRequest
                {
                    Kind = kind,
                    Mechanism = "raw",
                    Key = kind == "key" ? "A" : null,
                    Text = kind == "type" ? "text" : null,
                };

                WindowsXamlInputTargeting.FocusKeyboardTarget(target, request);

                Assert.Same(child, FocusManager.GetFocusedElement(target.XamlRoot));
            }
            finally
            {
                root.Children.Remove(target);
            }
            return true;
        });
    }
}
