namespace MauiAndroidTestHost;

public partial class MainPage : ContentPage
{
    public static readonly BindableProperty FixtureValueProperty = BindableProperty.Create(
        nameof(FixtureValue), typeof(string), typeof(MainPage), "fixture-default");

    public MainPage()
    {
        InitializeComponent();
        RunCommand = new Command<string?>(value => statusLabel.Text = $"Ran: {value}");
        MutationCommand = new Command(ToggleDynamicChild);
        TransientCommand = new Command(async () => await PulseTransientChildAsync());
        expandPicker.ItemsSource = new[] { "Alpha", "Beta", "Gamma" };
        BindingContext = this;
    }

    public string FixtureValue
    {
        get => (string)GetValue(FixtureValueProperty);
        set => SetValue(FixtureValueProperty, value);
    }

    public Command<string?> RunCommand { get; }
    public Command MutationCommand { get; }
    public Command TransientCommand { get; }

    private void ToggleDynamicChild()
    {
        var existing = dynamicHost.Children
            .OfType<Label>()
            .FirstOrDefault(label => label.AutomationId == "dynamicChild");
        if (existing is null)
        {
            dynamicHost.Children.Add(new Label
            {
                AutomationId = "dynamicChild",
                Text = "Added",
            });
        }
        else
        {
            dynamicHost.Children.Remove(existing);
        }
    }

    private async Task PulseTransientChildAsync()
    {
        var child = new Label
        {
            AutomationId = "transientChild",
            Text = "Brief",
        };
        dynamicHost.Children.Add(child);
        transientStatus.Text = "Pulsed";
        await Task.Delay(50);
        dynamicHost.Children.Remove(child);
        transientStatus.Text = "Stable";
    }
}
