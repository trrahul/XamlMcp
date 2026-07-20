using Microsoft.Maui.Storage;

namespace MauiSampleApp;

internal static class MauiNativeDialog
{
    public static async Task<string> OpenAsync()
    {
        var result = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "XamlMcp MAUI fixture picker",
        });
        return result?.FileName ?? "Dialog cancelled";
    }
}
