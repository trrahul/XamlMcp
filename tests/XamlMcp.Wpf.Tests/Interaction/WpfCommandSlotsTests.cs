using System.Windows.Controls;
using System.Windows.Input;
using XamlMcp.Wpf.Interaction;
using Xunit;

namespace XamlMcp.Wpf.Tests.Interaction;

public sealed class WpfCommandSlotsTests
{
    [Fact]
    public async Task Discovery_Should_Describe_Public_ICommand_Properties_And_Parameters()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var button = new Button { Command = new DisabledCommand(), CommandParameter = "value" };
            var slot = Assert.Single(WpfCommandSlots.Discover(button),
                candidate => candidate.Command.Name == nameof(Button.Command));
            var dto = WpfCommandSlots.Describe(button, slot);

            Assert.Equal(nameof(System.Windows.Controls.Primitives.ButtonBase), dto.OwnerType);
            Assert.Equal(nameof(Button.Command), dto.CommandProperty);
            Assert.Equal(nameof(Button.CommandParameter), dto.ParameterProperty);
            Assert.False(dto.CanExecute);
            return 0;
        });
    }

    private sealed class DisabledCommand : ICommand
    {
        public bool CanExecute(object? parameter) => false;
        public void Execute(object? parameter) { }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
