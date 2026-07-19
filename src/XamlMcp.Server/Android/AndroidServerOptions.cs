using System.Text.RegularExpressions;

namespace XamlMcp.Server.Android;

/// <summary>Validated Android catalog options parsed without consuming unrelated server flags.</summary>
internal sealed record AndroidServerOptions(
    IReadOnlyList<string> Packages,
    string? DeviceSerial)
{
    private static readonly Regex s_package = new(
        "^[A-Za-z][A-Za-z0-9_]*(\\.[A-Za-z][A-Za-z0-9_]*)+$",
        RegexOptions.CultureInvariant);
    private static readonly Regex s_serial = new(
        "^[A-Za-z0-9][A-Za-z0-9._:-]*$",
        RegexOptions.CultureInvariant);

    public bool Enabled => Packages.Count != 0;

    public static AndroidServerOptions Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var packages = new List<string>();
        string? device = null;
        var deviceSeen = false;
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (argument == "--android-package")
            {
                packages.Add(RequiredFollowing(arguments, ref index, argument));
            }
            else if (argument.StartsWith("--android-package=", StringComparison.Ordinal))
            {
                packages.Add(RequiredInline(argument, "--android-package="));
            }
            else if (argument == "--android-device")
            {
                if (deviceSeen) { throw new ArgumentException("Specify --android-device at most once."); }
                deviceSeen = true;
                device = RequiredFollowing(arguments, ref index, argument);
            }
            else if (argument.StartsWith("--android-device=", StringComparison.Ordinal))
            {
                if (deviceSeen) { throw new ArgumentException("Specify --android-device at most once."); }
                deviceSeen = true;
                device = RequiredInline(argument, "--android-device=");
            }
        }

        foreach (var package in packages)
        {
            ValidatePackage(package);
        }
        if (device is not null) { ValidateSerial(device); }
        return new AndroidServerOptions(
            packages.Distinct(StringComparer.Ordinal).ToArray(),
            device);
    }

    internal static void ValidatePackage(string package)
    {
        if (string.IsNullOrEmpty(package) || package.Length > 255 || !s_package.IsMatch(package))
        {
            throw new ArgumentException("Android application id is invalid.", nameof(package));
        }
    }

    internal static void ValidateSerial(string serial)
    {
        if (string.IsNullOrEmpty(serial) || serial.Length > 255 || !s_serial.IsMatch(serial))
        {
            throw new ArgumentException("Android device serial is invalid.", nameof(serial));
        }
    }

    private static string RequiredFollowing(
        IReadOnlyList<string> arguments,
        ref int index,
        string option)
    {
        if (++index >= arguments.Count || string.IsNullOrWhiteSpace(arguments[index]))
        {
            throw new ArgumentException($"{option} requires a value.");
        }
        return arguments[index];
    }

    private static string RequiredInline(string argument, string prefix)
    {
        var value = argument[prefix.Length..];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{prefix[..^1]} requires a value.");
        }
        return value;
    }
}
