namespace cGitDiff.Core.Status;

/// <summary>One changed path from `status --porcelain=v2 -z`.</summary>
public sealed record StatusEntry(
    string Path,
    string? OriginalPath,
    StatusCode IndexStatus,
    StatusCode WorktreeStatus,
    StatusConflictKind Conflict,
    bool IsSubmodule,
    bool IsUntracked)
{
    public bool IsConflicted => Conflict != StatusConflictKind.None;

    public bool IsStaged => !IsConflicted && !IsUntracked && IndexStatus != StatusCode.Unmodified && IndexStatus != StatusCode.Ignored;

    public bool IsUnstaged => !IsConflicted && (IsUntracked || (WorktreeStatus != StatusCode.Unmodified && WorktreeStatus != StatusCode.Ignored));
}
