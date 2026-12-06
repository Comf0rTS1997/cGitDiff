namespace cGitDiff.Core.FileHistory;

/// <summary>The commits that arrived since the last batch, newest first; the stream sends about BatchSize of them at a time.</summary>
public sealed record FileHistoryBatch(IReadOnlyList<FileHistoryEntry> Entries, bool IsLast)
{
    public const int BatchSize = 200;
}
