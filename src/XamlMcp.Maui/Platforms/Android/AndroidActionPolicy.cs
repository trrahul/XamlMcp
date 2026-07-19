namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Maps live Android accessibility action IDs to the protocol's honest action surface.</summary>
internal static class AndroidActionPolicy
{
    internal const int Select = 4;
    internal const int ClearSelection = 8;
    internal const int Click = 16;
    internal const int ScrollForward = 4096;
    internal const int ScrollBackward = 8192;
    internal const int Expand = 262144;
    internal const int Collapse = 524288;
    internal const int SetText = 2097152;
    internal const int SetProgress = 16908349;

    public static IReadOnlyList<string> GetPatterns(
        IReadOnlyCollection<int> actionIds,
        bool enabled,
        bool editable,
        bool rangeWritable,
        bool multiSelect)
    {
        ArgumentNullException.ThrowIfNull(actionIds);
        if (!enabled) { return []; }
        var result = new List<string>();
        if (actionIds.Contains(Click)) { result.Add("invoke"); }
        if (actionIds.Contains(Select))
        {
            result.Add("select");
            if (multiSelect) { result.Add("addToSelection"); }
        }
        if (actionIds.Contains(ClearSelection)) { result.Add("removeFromSelection"); }
        if (actionIds.Contains(Expand)) { result.Add("expand"); }
        if (actionIds.Contains(Collapse)) { result.Add("collapse"); }
        if (editable && actionIds.Contains(SetText)) { result.Add("value"); }
        if (rangeWritable && actionIds.Contains(SetProgress)) { result.Add("rangeValue"); }
        if (actionIds.Contains(ScrollForward) || actionIds.Contains(ScrollBackward))
        { result.Add("scroll"); }
        return Order(result);
    }

    public static int ActionId(string pattern)
        => pattern switch
        {
            "invoke" => Click,
            "select" or "addToSelection" => Select,
            "removeFromSelection" => ClearSelection,
            "expand" => Expand,
            "collapse" => Collapse,
            "value" => SetText,
            "rangeValue" => SetProgress,
            _ => throw new ArgumentException($"Unknown Android action pattern '{pattern}'.", nameof(pattern)),
        };

    public static float ToNativeRangeValue(
        double logicalValue,
        double logicalMinimum,
        double logicalMaximum,
        float nativeMinimum,
        float nativeMaximum)
    {
        if (!double.IsFinite(logicalValue)
            || !double.IsFinite(logicalMinimum)
            || !double.IsFinite(logicalMaximum)
            || logicalMaximum <= logicalMinimum
            || logicalValue < logicalMinimum
            || logicalValue > logicalMaximum
            || !float.IsFinite(nativeMinimum)
            || !float.IsFinite(nativeMaximum)
            || nativeMaximum <= nativeMinimum)
        {
            throw new ArgumentOutOfRangeException(nameof(logicalValue));
        }
        var fraction = (logicalValue - logicalMinimum) / (logicalMaximum - logicalMinimum);
        return (float)(nativeMinimum + fraction * (nativeMaximum - nativeMinimum));
    }

    public static string PostActionText(object? logicalElement, string? accessibilityText)
        => logicalElement is Microsoft.Maui.ITextInput input
            ? input.Text ?? string.Empty
            : accessibilityText ?? string.Empty;

    private static IReadOnlyList<string> Order(IEnumerable<string> patterns)
    {
        string[] order = [
            "invoke", "select", "removeFromSelection", "addToSelection",
            "expand", "collapse", "value", "rangeValue", "scroll",
        ];
        var set = patterns.ToHashSet(StringComparer.Ordinal);
        return order.Where(set.Contains).ToArray();
    }
}
