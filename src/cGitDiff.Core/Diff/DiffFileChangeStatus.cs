namespace cGitDiff.Core.Diff;

/// <summary>The kind of change a file went through between two sides of a diff.</summary>
public enum DiffFileChangeStatus
{
    Modified,
    Added,
    Deleted,
    Renamed,
    Copied,
    TypeChanged,
    Unmerged,
}
