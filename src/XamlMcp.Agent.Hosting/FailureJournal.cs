using System.Text;
using System.Text.RegularExpressions;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Thread-safe, bounded failure evidence scoped to one authenticated attachment.</summary>
public sealed partial class FailureJournal
{
    private readonly object _gate = new();
    private readonly Queue<FailureEntryDto> _entries = new();
    private string _scope = Guid.NewGuid().ToString("N");
    private long _version;

    /// <summary>Starts a fresh attachment scope and discards retained evidence.</summary>
    public void BeginAttachment()
    {
        lock (_gate)
        {
            _scope = Guid.NewGuid().ToString("N");
            _version = 0;
            _entries.Clear();
        }
    }

    /// <summary>Returns the current attachment cursor.</summary>
    public FailureCursorDto Cursor
    {
        get
        {
            lock (_gate)
            {
                return new FailureCursorDto(_scope, _version);
            }
        }
    }

    /// <summary>Records one sanitized entry and evicts evidence beyond the retention bound.</summary>
    public void Record(string kind, string category, string message, string? sourceType)
    {
        lock (_gate)
        {
            var sequence = ++_version;
            _entries.Enqueue(new FailureEntryDto(
                sequence,
                DateTimeOffset.UtcNow,
                SanitizeToken(kind),
                SanitizeToken(category),
                SanitizeMessage(message),
                sourceType is null ? null : SanitizeToken(sourceType)));
            while (_entries.Count > FailureRules.RetainedEntries)
            {
                _entries.Dequeue();
            }
        }
    }

    /// <summary>Reads a bounded page after the supplied attachment-scoped cursor.</summary>
    public FailuresResult Read(FailuresRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxEntries is < 1 or > FailureRules.MaximumMaxEntries)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"maxEntries must be between 1 and {FailureRules.MaximumMaxEntries}.");
        }

        HashSet<string>? categories = null;
        if (request.Categories is { } requestedCategories)
        {
            categories = new HashSet<string>(StringComparer.Ordinal);
            if (requestedCategories.Count is < 1 or > FailureRules.MaximumCategories
                || requestedCategories.Any(category =>
                    string.IsNullOrWhiteSpace(category)
                    || category.Length > FailureRules.MaximumCategoryLength
                    || !categories.Add(category)))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.InvalidQuery,
                    $"categories must contain 1 through {FailureRules.MaximumCategories} distinct tokens of at most {FailureRules.MaximumCategoryLength} characters.");
            }
        }

        lock (_gate)
        {
            var baseline = request.Cursor?.Version ?? 0;
            if (request.Cursor is { } cursor
                && (!string.Equals(cursor.Scope, _scope, StringComparison.Ordinal)
                    || cursor.Version < 0
                    || cursor.Version > _version))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.StaleFailureCursor,
                    "The failure cursor belongs to a different or expired attachment.");
            }

            var matching = _entries
                .Where(entry => entry.Sequence > baseline
                    && (categories is null || categories.Contains(entry.Category)))
                .ToArray();
            var entries = matching.Take(request.MaxEntries).ToArray();
            var nextVersion = matching.Length > entries.Length && entries.Length > 0
                ? entries[^1].Sequence
                : _version;
            return new FailuresResult(
                new FailureCursorDto(_scope, nextVersion),
                entries,
                matching.Length,
                matching.Length > entries.Length);
        }
    }

    private static string SanitizeMessage(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var noValues = QuotedValueRegex().Replace(message, "<redacted>");
        var noPaths = AbsolutePathRegex().Replace(noValues, "<path>");
        var builder = new StringBuilder(noPaths.Length);
        var previousWasSpace = false;
        foreach (var character in noPaths)
        {
            var projected = char.IsControl(character) || char.IsWhiteSpace(character) ? ' ' : character;
            if (projected == ' ' && previousWasSpace)
            {
                continue;
            }
            builder.Append(projected);
            previousWasSpace = projected == ' ';
        }

        var singleLine = builder.ToString().Trim();
        return ProtocolText.TruncateDisplay(
            singleLine,
            FailureRules.MaximumMessageLength - 1) ?? string.Empty;
    }

    private static string SanitizeToken(string value)
        => ProtocolText.TruncateDisplay(value.Trim(), 63) ?? string.Empty;

    [GeneratedRegex(@"(?i)(?:[a-z]:\\(?:[^\\\s]+\\)*[^\\\s]*|(?<![\w:])/(?:[^/\s]+/)*[^/\s]*)")]
    private static partial Regex AbsolutePathRegex();

    [GeneratedRegex(@"(['""])(?:\\.|(?!\1)[^\\\r\n])*\1")]
    private static partial Regex QuotedValueRegex();
}
