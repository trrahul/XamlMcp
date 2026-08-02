using XamlMcp.Protocol;

namespace XamlMcp.Agent.Hosting.SourceLocations;

/// <summary>Formats XAML source metadata without exposing arbitrary absolute file paths.</summary>
public static class SourceLocationFormatter
{
    /// <summary>Returns a safe source location, or null when the metadata is incomplete.</summary>
    public static SourceLocationDto? Format(
        Uri? sourceUri,
        int line,
        int column,
        string? configuredRoot = null,
        string? workingDirectory = null)
    {
        if (sourceUri is null || line < 1 || column < 1)
        {
            return null;
        }

        if (!sourceUri.IsFile)
        {
            return new SourceLocationDto(sourceUri.ToString(), line, column, false);
        }

        try
        {
            var sourcePath = Path.GetFullPath(sourceUri.LocalPath);
            foreach (var root in ApprovedRoots(configuredRoot, workingDirectory))
            {
                var relative = Path.GetRelativePath(root, sourcePath);
                if (IsContained(relative))
                {
                    return new SourceLocationDto(
                        relative.Replace(Path.DirectorySeparatorChar, '/'),
                        line,
                        column,
                        false);
                }
            }

            return new SourceLocationDto(Path.GetFileName(sourcePath), line, column, true);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            var leaf = Path.GetFileName(sourceUri.LocalPath);
            return string.IsNullOrEmpty(leaf)
                ? null
                : new SourceLocationDto(leaf, line, column, true);
        }
    }

    private static IEnumerable<string> ApprovedRoots(string? configuredRoot, string? workingDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configuredRoot))
        {
            yield return Path.GetFullPath(configuredRoot);
        }
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            yield return Path.GetFullPath(workingDirectory);
        }
    }

    private static bool IsContained(string relative)
        => !Path.IsPathRooted(relative)
           && !string.Equals(relative, "..", StringComparison.Ordinal)
           && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
           && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
}
