using System.Windows.Input;
using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Values;

public sealed class MauiCommandServiceTests
{
    [Fact]
    public void Calling_GetProps_Should_Advertise_The_Executable_Command_Slot()
    {
        var command = new RecordingCommand();
        var button = new Button { Command = command, CommandParameter = "fallback" };
        var (registry, reference) = Record(button);

        var result = new MauiPropertyService(registry).GetProps(new PropsRequest { Ref = reference });

        Assert.Contains("command", result.Patterns);
        var slot = Assert.Single(result.CommandSlots, item => item.CommandProperty == nameof(Button.Command));
        Assert.Equal(nameof(Button.CommandParameter), slot.ParameterProperty);
        Assert.True(slot.CanExecute);
    }

    [Fact]
    public void Calling_InvokeAction_Should_Execute_The_Selected_Command_With_The_Fallback_Parameter()
    {
        var command = new RecordingCommand();
        var button = new Button { Command = command, CommandParameter = "fallback" };
        var (registry, reference) = Record(button);

        var result = new MauiCommandService(registry).InvokeAction(new ActionRequest
        {
            Ref = reference,
            Pattern = "command",
            CommandProperty = nameof(Button.Command),
        });

        Assert.Equal("command", result.Pattern);
        Assert.Equal("fallback", command.LastParameter);
    }

    [Fact]
    public void Calling_InvokeAction_With_Args_Should_Override_The_Property_Parameter()
    {
        var command = new RecordingCommand();
        var button = new Button { Command = command, CommandParameter = "fallback" };
        var (registry, reference) = Record(button);

        new MauiCommandService(registry).InvokeAction(new ActionRequest
        {
            Ref = reference,
            Pattern = "command",
            CommandProperty = nameof(Button.Command),
            Args = new ValueDto(ValueKind.String, "override", null, null, false),
        });

        Assert.Equal("override", command.LastParameter);
    }

    [Fact]
    public void Calling_InvokeAction_When_CanExecute_Is_False_Should_Return_Cannot_Execute()
    {
        var button = new Button { Command = new RecordingCommand(canExecute: false) };
        var (registry, reference) = Record(button);

        var exception = Assert.Throws<InspectorRpcException>(
            () => new MauiCommandService(registry).InvokeAction(new ActionRequest
            {
                Ref = reference,
                Pattern = "command",
            }));

        Assert.Equal(InspectorErrorCode.CannotExecute, exception.Code);
    }

    [Fact]
    public void Calling_InvokeAction_With_Several_Command_Slots_Should_Require_Selection()
    {
        var view = new DualCommandView
        {
            FirstCommand = new RecordingCommand(),
            SecondCommand = new RecordingCommand(),
        };
        var (registry, reference) = Record(view);

        var exception = Assert.Throws<InspectorRpcException>(
            () => new MauiCommandService(registry).InvokeAction(new ActionRequest
            {
                Ref = reference,
                Pattern = "command",
            }));

        Assert.Equal(InspectorErrorCode.AmbiguousCommand, exception.Code);
    }

    [Fact]
    public void Calling_InvokeAction_With_A_Noncommand_Pattern_Should_Return_Unsupported()
    {
        var (registry, reference) = Record(new Button());

        var exception = Assert.Throws<InspectorRpcException>(
            () => new MauiCommandService(registry).InvokeAction(new ActionRequest
            {
                Ref = reference,
                Pattern = "invoke",
            }));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
    }

    private static (MauiNodeRegistry Registry, NodeRef Ref) Record(IVisualTreeElement node)
    {
        var registry = new MauiNodeRegistry();
        var snapshot = registry.BeginSnapshot();
        var nodeId = registry.Record(node);
        return (registry, new NodeRef(snapshot, nodeId));
    }

    private sealed class RecordingCommand(bool canExecute = true) : ICommand
    {
        public object? LastParameter { get; private set; }
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute;
        public void Execute(object? parameter) => LastParameter = parameter;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class DualCommandView : ContentView
    {
        public ICommand? FirstCommand { get; init; }
        public ICommand? SecondCommand { get; init; }
    }
}
