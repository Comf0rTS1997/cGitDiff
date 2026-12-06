namespace cGitDiff.Core.Stash;

/// <summary>Whether applying a stash also puts back what was staged; the default puts it back, as git stash --index does.</summary>
public enum StashRestoreMode
{
    WithIndex,
    WithoutIndex,
}
