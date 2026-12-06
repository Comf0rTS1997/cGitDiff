using cGitDiff.Core.Git;

namespace cGitDiff.Core.Stash;

/// <summary>Recognizes why git refused to apply a stash.</summary>
public static class StashApplyFailure
{
    private const string IndexRefusedText = "Try without --index";

    /// <summary>True when git could not put the staged state back, so the UI can offer an apply without it.</summary>
    public static bool IsIndexRefused(GitError error)
    {
        return error.Stderr.Contains(IndexRefusedText, StringComparison.OrdinalIgnoreCase);
    }
}
