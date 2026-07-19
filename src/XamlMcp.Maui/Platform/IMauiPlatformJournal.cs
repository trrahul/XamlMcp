namespace XamlMcp.Maui.Platform;

/// <summary>Provides bounded transient platform changes observed between two versions.</summary>
internal interface IMauiPlatformJournal
{
    long Version { get; }
    MauiPlatformJournalSlice Since(long version, int maxEntries);
}

internal sealed record MauiPlatformJournalEntry(long Version, string Kind, string Path);

internal sealed record MauiPlatformJournalSlice(
    IReadOnlyList<MauiPlatformJournalEntry> Entries,
    int Total);
