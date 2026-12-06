namespace cGitDiff.Core.History;

/// <summary>A page of the log stream; the stream sends about BatchSize commits at a time.</summary>
public sealed record HistoryCommitBatch(HistoryCommitHeader[] Commits, bool IsLast)
{
    public const int BatchSize = 500;
}
