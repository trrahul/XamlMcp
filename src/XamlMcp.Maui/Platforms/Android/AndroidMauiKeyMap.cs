namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Protocol key names mapped to stable Android KeyEvent key-code values.</summary>
internal static class AndroidMauiKeyMap
{
    private static readonly IReadOnlyDictionary<string, int> s_keys =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["backspace"] = 67, ["tab"] = 61, ["enter"] = 66, ["escape"] = 111,
            ["space"] = 62, ["left"] = 21, ["up"] = 19, ["right"] = 22, ["down"] = 20,
            ["home"] = 122, ["end"] = 123, ["pageup"] = 92, ["pagedown"] = 93,
            ["delete"] = 112,
        };

    public static int Resolve(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (s_keys.TryGetValue(key, out var code)) { return code; }
        if (key.Length == 1)
        {
            var character = char.ToUpperInvariant(key[0]);
            if (character is >= 'A' and <= 'Z') { return 29 + character - 'A'; }
            if (character is >= '0' and <= '9') { return 7 + character - '0'; }
        }
        throw new ArgumentException($"Android has no mapped key '{key}'.", nameof(key));
    }
}
