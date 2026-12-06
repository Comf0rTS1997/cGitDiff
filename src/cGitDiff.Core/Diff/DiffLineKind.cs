namespace cGitDiff.Core.Diff;

/// <summary>What a line of a hunk is.</summary>
public enum DiffLineKind
{
    Context,
    Added,
    Removed,
    NoNewline,
}
