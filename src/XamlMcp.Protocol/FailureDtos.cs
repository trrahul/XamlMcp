namespace XamlMcp.Protocol;

/// <summary>Bounds for the attachment-scoped XAML failure journal.</summary>
public static class FailureRules
{
    /// <summary>Maximum entries retained for one authenticated attachment.</summary>
    public const int RetainedEntries = 512;
    /// <summary>Default entries returned by one query.</summary>
    public const int DefaultMaxEntries = 50;
    /// <summary>Maximum entries returned by one query.</summary>
    public const int MaximumMaxEntries = 100;
    /// <summary>Maximum UTF-16 units in a projected failure message, including truncation marker.</summary>
    public const int MaximumMessageLength = 512;
    /// <summary>Maximum exact category filters accepted by one query.</summary>
    public const int MaximumCategories = 16;
    /// <summary>Maximum UTF-16 units in one category filter.</summary>
    public const int MaximumCategoryLength = 64;
}

/// <summary>An opaque attachment scope plus the last observed journal version.</summary>
public sealed record FailureCursorDto(string Scope, long Version);

/// <summary>One bounded failure observation with no snapshot-scoped references or stack trace.</summary>
public sealed record FailureEntryDto(
    long Sequence,
    DateTimeOffset ObservedAtUtc,
    string Kind,
    string Category,
    string Message,
    string? SourceType);

/// <summary>Reads failures after a cursor; null starts at the beginning of retained evidence.</summary>
public sealed record FailuresRequest
{
    /// <summary>Exclusive baseline; null reads retained evidence from the beginning.</summary>
    public FailureCursorDto? Cursor { get; init; }
    /// <summary>Optional exact category filters; null reads every category.</summary>
    public IReadOnlyList<string>? Categories { get; init; }
    /// <summary>Requested page size from 1 through <see cref="FailureRules.MaximumMaxEntries"/>.</summary>
    public int MaxEntries { get; init; } = FailureRules.DefaultMaxEntries;
}

/// <summary>A bounded failure page and the cursor immediately after all currently observed entries.</summary>
public sealed record FailuresResult(
    FailureCursorDto NextCursor,
    IReadOnlyList<FailureEntryDto> Entries,
    int Total,
    bool Truncated);
