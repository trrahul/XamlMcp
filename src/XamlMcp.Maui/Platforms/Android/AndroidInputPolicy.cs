using XamlMcp.Protocol;

namespace XamlMcp.Maui.Platforms.Android;

internal enum AndroidInputStepKind
{
    TouchDown,
    TouchMove,
    TouchUp,
    Scroll,
    KeyDown,
    KeyUp,
    CommitText,
}

internal sealed record AndroidInputStep(
    AndroidInputStepKind Kind,
    double Horizontal = 0,
    double Vertical = 0,
    int? KeyCode = null,
    string? Text = null);

/// <summary>SDK-free validation and event ordering for Android routed input.</summary>
internal static class AndroidInputPolicy
{
    public static IReadOnlyList<AndroidInputStep> Plan(InputRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.Mechanism, "routed", StringComparison.Ordinal))
        {
            throw new ArgumentException("Android MAUI supports routed input only.", nameof(request));
        }
        return request.Kind switch
        {
            "click" => Click(request),
            "move" => [new(AndroidInputStepKind.TouchMove)],
            "wheel" => [new(AndroidInputStepKind.Scroll, request.DeltaX, request.DeltaY)],
            "key" => Key(request),
            "type" when request.Text is not null
                => [new(AndroidInputStepKind.CommitText, Text: request.Text)],
            "type" => throw new ArgumentException("type requires text.", nameof(request)),
            _ => throw new ArgumentException($"Unknown Android input kind '{request.Kind}'.", nameof(request)),
        };
    }

    public static int KeyCode(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return AndroidMauiKeyMap.Resolve(key);
    }

    public static bool CompletesStep(
        AndroidInputStepKind kind,
        bool handled,
        bool sequenceStarted)
        => handled
            || (kind == AndroidInputStepKind.TouchMove && !sequenceStarted)
            || (kind == AndroidInputStepKind.KeyUp && sequenceStarted);

    private static IReadOnlyList<AndroidInputStep> Click(InputRequest request)
    {
        if (!string.Equals(request.Button, "left", StringComparison.Ordinal)
            || request.ClickCount != 1)
        {
            throw new ArgumentException(
                "Android touch click supports one primary click.", nameof(request));
        }
        return [new(AndroidInputStepKind.TouchDown), new(AndroidInputStepKind.TouchUp)];
    }

    private static IReadOnlyList<AndroidInputStep> Key(InputRequest request)
    {
        var code = KeyCode(request.Key ?? throw new ArgumentException("key requires a key name."));
        return request.Direction switch
        {
            "down" => [new(AndroidInputStepKind.KeyDown, KeyCode: code)],
            "up" => [new(AndroidInputStepKind.KeyUp, KeyCode: code)],
            "press" => [
                new(AndroidInputStepKind.KeyDown, KeyCode: code),
                new(AndroidInputStepKind.KeyUp, KeyCode: code),
            ],
            _ => throw new ArgumentException("key direction must be down, up, or press.", nameof(request)),
        };
    }
}
