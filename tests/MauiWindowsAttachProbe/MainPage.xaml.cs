namespace MauiWindowsAttachProbe;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
        MutationCommand = new Command(() => dynamicHost.Children.Add(new Label
        {
            AutomationId = "consumerDynamicChild",
            Text = "Added by package consumer",
        }));
        BindingContext = this;
    }

    public Command MutationCommand { get; }

    private void OnInvokeClicked(object? sender, EventArgs args) => consumerStatus.Text = "Invoked";
}
