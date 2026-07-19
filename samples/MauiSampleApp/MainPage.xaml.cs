namespace MauiSampleApp;

public partial class MainPage : ContentPage
{
    public static readonly BindableProperty FixtureValueProperty = BindableProperty.Create(
        nameof(FixtureValue), typeof(string), typeof(MainPage), "fixture-default");

    public MainPage()
    {
        InitializeComponent();
        RunCommand = new Command<string?>(value => statusLabel.Text = $"Ran: {value}");
        BindingContext = this;
    }

    public string FixtureValue
    {
        get => (string)GetValue(FixtureValueProperty);
        set => SetValue(FixtureValueProperty, value);
    }

    public Command<string?> RunCommand { get; }
}
