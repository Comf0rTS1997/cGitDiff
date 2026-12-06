using cGitDiff.Core.Diff;

namespace cGitDiff.Core.History;

/// <summary>Everything loaded on demand for one commit: full message, signature, refs and changed files.</summary>
public sealed record HistoryCommitDetails(
    HistoryCommitHeader Header,
    string Message,
    HistoryCommitSignature Signature,
    IReadOnlyList<string> Refs,
    IReadOnlyList<DiffFileChange> Files)
{
    public bool IsSigned => Signature != HistoryCommitSignature.None;
}
