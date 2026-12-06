using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;

namespace cGitDiff.Diff;

/// <summary>Where a file diff comes from; with it the view can reload on a whitespace change, expand collapsed lines and show images.</summary>
public sealed record DiffLocation(RepoContext Repo, DiffTarget Target, string Path, string? OldPath);

/// <summary>Which diff the view shows when staging: the unstaged one (stage, discard) or the staged one (unstage).</summary>
public enum DiffStagingSide
{
    Unstaged,
    Staged,
}

/// <summary>What the content area of the diff view shows.</summary>
public enum DiffViewState
{
    Empty,
    Text,
    Image,
    Binary,
    NoChanges,
    Gated,
    LfsMissing,
    Failed,
}
