using System.Windows.Input;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.WinUI.Interaction;
using Xunit;

namespace XamlMcp.WinUI.Tests.Interaction;

public sealed class WinUiCommandSlotsTests
{
    [Fact]
    public async Task Discovery_Should_Describe_Public_Command_Properties_And_Parameters()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var button = new Button { Command = new DisabledCommand(), CommandParameter = "value" };
            var slot = Assert.Single(WinUiCommandSlots.Discover(button),
                candidate => candidate.Command.Name == nameof(Button.Command));
            var dto = WinUiCommandSlots.Describe(button, slot);

            Assert.Equal(nameof(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase), dto.OwnerType);
            Assert.Equal(nameof(Button.Command), dto.CommandProperty);
            Assert.Equal(nameof(Button.CommandParameter), dto.ParameterProperty);
            Assert.False(dto.CanExecute);
            return true;
        });
    }

    private sealed class DisabledCommand : ICommand
    {
        public bool CanExecute(object? parameter) => false;
        public void Execute(object? parameter) { }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
