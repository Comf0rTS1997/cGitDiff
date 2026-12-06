namespace cGitDiff.Core.Status;

/// <summary>A porcelain v2 change letter for one side of a path.</summary>
public enum StatusCode
{
    Unmodified,
    Modified,
    TypeChanged,
    Added,
    Deleted,
    Renamed,
    Copied,
    Unmerged,
    Untracked,
    Ignored,
}
