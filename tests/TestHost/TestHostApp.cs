using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Themes.Simple;
using Avalonia.Data;
using Avalonia.Data.Converters;
using System.Globalization;

namespace TestHost;

/// <summary>
/// Code-only fixture app (no .axaml/build-task dependency): a window with a counter button/text
/// and a flyout button, exposing recognizable named nodes for tree-based lookup.
/// </summary>
public sealed class TestHostApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new SimpleTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = CreateMainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Window CreateMainWindow()
    {
        var counterText = new TextBlock { Name = "counterText", Text = "0" };
        var counter = 0;

        var incrementButton = new Button { Name = "incrementButton", Content = "Increment" };
        incrementButton.Click += (_, _) =>
        {
            counter++;
            counterText.Text = counter.ToString();
        };

        var flyoutButton = new Button { Name = "flyoutButton", Content = "Show flyout" };
        FlyoutBase.SetAttachedFlyout(
            flyoutButton,
            new Flyout { Content = new TextBlock { Text = "flyout content" } });
        // SetAttachedFlyout alone never opens the flyout; clicking must show it explicitly.
        flyoutButton.Click += (_, _) => FlyoutBase.ShowAttachedFlyout(flyoutButton);

        var inputText = new TextBox { Name = "inputText", Width = 200 };
        var optionCheck = new CheckBox { Name = "optionCheck", Content = "Option" };
        var commandStatus = new TextBlock { Name = "commandStatus", Text = "idle" };
        var commandButton = new Button
        {
            Name = "commandButton",
            Content = "Run command",
            Command = new DelegateCommand(parameter => commandStatus.Text = $"ran:{parameter}"),
            CommandParameter = "42",
        };
        var asyncStateText = new TextBlock
        {
            Name = "asyncStateText",
            Text = "ready",
            IsVisible = false,
        };
        var asyncTrigger = new Button { Name = "asyncTrigger", Content = "Schedule state" };
        asyncTrigger.Click += async (_, _) =>
        {
            await Task.Delay(100);
            asyncStateText.IsVisible = true;
        };

        var bindingSource = new BindingFixture("Ada");
        var bindingHealthy = BoundText("bindingHealthy", new Binding("Name"), bindingSource);
        var bindingMissingSource = BoundText("bindingMissingSource", new Binding("Name"), null);
        var bindingWrongPath = BoundText("bindingWrongPath", new Binding("Missing"), bindingSource);
        var bindingConverterFailure = BoundText(
            "bindingConverterFailure",
            new Binding("Name") { Converter = ThrowingConverter.Instance },
            bindingSource);
        var failureTrigger = new Button { Name = "failureTrigger", Content = "Trigger binding failure" };
        failureTrigger.Click += (_, _) =>
            bindingWrongPath.Bind(TextBlock.TextProperty, new Binding("MissingAfterAction"));

        // Opens a NATIVE save dialog, invisible to the tree; only reachable via dialog-wait/dialog-act.
        var saveDialogButton = new Button { Name = "saveDialogButton", Content = "Save As…" };
        saveDialogButton.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(saveDialogButton)!;
            var file = await top.StorageProvider.SaveFilePickerAsync(
                new Avalonia.Platform.Storage.FilePickerSaveOptions { SuggestedFileName = "xamlmcp-live.txt" });
            if (file is not null)
            {
                await System.IO.File.WriteAllTextAsync(file.Path.LocalPath, "driver-live");
            }
        };

        // Opens a NATIVE folder picker; its edit control is aid 1152, not the 1001/1148 the
        // file dialogs use.
        var folderDialogButton = new Button { Name = "folderDialogButton", Content = "Add Folder…" };
        folderDialogButton.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(folderDialogButton)!;
            var folders = await top.StorageProvider.OpenFolderPickerAsync(
                new Avalonia.Platform.Storage.FolderPickerOpenOptions());
            if (folders.Count > 0)
            {
                await System.IO.File.WriteAllTextAsync(
                    System.IO.Path.Combine(folders[0].Path.LocalPath, "folder-live.txt"), "folder-live");
            }
        };

        return new Window
        {
            Title = "TestHost",
            Width = 320,
            Height = 240,
            Content = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Children =
                {
                    incrementButton, counterText, flyoutButton,
                    inputText, optionCheck, commandStatus, commandButton, asyncTrigger, asyncStateText,
                    saveDialogButton,
                    folderDialogButton, bindingHealthy, bindingMissingSource, bindingWrongPath,
                    bindingConverterFailure, failureTrigger,
                },
            },
        };
    }

    private static TextBlock BoundText(string name, Binding binding, object? dataContext)
    {
        var target = new TextBlock { Name = name, DataContext = dataContext };
        target.Bind(TextBlock.TextProperty, binding);
        return target;
    }

    private sealed record BindingFixture(string Name);

    private sealed class ThrowingConverter : IValueConverter
    {
        public static ThrowingConverter Instance { get; } = new();

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new InvalidOperationException("converter boom");

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}

/// <summary>Minimal ICommand for automation/command-slot tests; always executable.</summary>
internal sealed class DelegateCommand(Action<object?> execute) : System.Windows.Input.ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
}
