namespace cGitDiff.Core.Diff;

/// <summary>One file of a change list; Additions and Deletions are null for binary or unmeasured files.</summary>
public sealed record DiffFileChange(
    string Path,
    string? OldPath,
    DiffFileChangeStatus Status,
    bool IsBinary,
    long? OldSize,
    long? NewSize,
    int? Additions,
    int? Deletions);
