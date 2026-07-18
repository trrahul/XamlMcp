using XamlMcp.Driver.Contracts;
using XamlMcp.Driver.Win32;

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

        // Junctions/symlinks under a root must not redirect the write outside it (review
        // finding Codex H5): the boundary check runs on final paths, both sides resolved.
        var resolved = ResolveFinalPath(full);
        foreach (var root in roots)
        {
            string fullRoot;
            try
            {
                fullRoot = Path.TrimEndingDirectorySeparator(ResolveFinalPath(Path.GetFullPath(root)));
            }
            catch (Exception)
            {
                continue; // a malformed configured root can never match; it must not crash validation
            }

            // Boundary-safe prefix: C:\Users\user must not admit C:\Users\user-evil.
            if (resolved.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)
                && (resolved.Length == fullRoot.Length
                    || resolved[fullRoot.Length] == Path.DirectorySeparatorChar
                    || resolved[fullRoot.Length] == Path.AltDirectorySeparatorChar))
            {
                return full;
            }
        }

        throw new DriverException(
            "path-not-allowed", "path is outside the configured driver file roots");
    }

    // Resolves the deepest existing directory ancestor to its final (reparse-free) form and
    // re-joins the not-yet-existing remainder, so the prefix check sees real locations.
    private static string ResolveFinalPath(string full)
    {
        var existing = full;
        var remainder = "";
        while (existing.Length > 0 && !Directory.Exists(existing))
        {
            var parent = Path.GetDirectoryName(existing);
            if (parent is null || parent.Length == 0)
            {
                return full; // nothing of the path exists (e.g. missing drive) - nothing to resolve
            }

            remainder = remainder.Length == 0
                ? Path.GetFileName(existing)
                : Path.Combine(Path.GetFileName(existing), remainder);
            existing = parent;
        }

        var final = NativeMethods.GetFinalPath(existing);
        if (final is null)
        {
            return full;
        }

        return remainder.Length == 0 ? final : Path.Combine(final, remainder);
    }
}
