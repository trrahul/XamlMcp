using XamlMcp.Driver.Contracts;

namespace XamlMcp.Driver;

/// <summary>Validates set-file-name paths against the configured roots (design §dialog-act).</summary>
public static class PathRoots
{
    // Bounded per design §Concurrency & limits.
    private const int MaxPathLength = 1024;
    private const int MaxPathDepth = 32;

    /// <summary>Returns the fully-qualified path, or throws path-not-allowed.</summary>
    public static string Validate(string? path, IReadOnlyList<string> roots)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > MaxPathLength)
        {
            throw new DriverException("path-not-allowed", "path is empty or exceeds the length bound");
        }

        // Relative paths would resolve against the server's cwd - an unrelated location.
        if (!Path.IsPathFullyQualified(path))
        {
            throw new DriverException("path-not-allowed", "path must be fully qualified");
        }

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception)
        {
            throw new DriverException("path-not-allowed", "path does not parse");
        }

        if (full.Count(c => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar) > MaxPathDepth)
        {
            throw new DriverException("path-not-allowed", "path exceeds the depth bound");
        }

        foreach (var root in roots)
        {
            var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            // Boundary-safe prefix: C:\Users\user must not admit C:\Users\user-evil.
            if (full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)
                && (full.Length == fullRoot.Length
                    || full[fullRoot.Length] == Path.DirectorySeparatorChar
                    || full[fullRoot.Length] == Path.AltDirectorySeparatorChar))
            {
                return full;
            }
        }

        throw new DriverException(
            "path-not-allowed", "path is outside the configured driver file roots");
    }
}
