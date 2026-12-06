using cGitDiff.Core.Git;

namespace cGitDiff.Core.Branch;

/// <summary>Recognizes why git refused to delete a branch.</summary>
public static class BranchDeleteFailure
{
    private const string NotFullyMergedText = "not fully merged";

    /// <summary>True when git refused -d because the branch has commits no other branch has, so the UI can offer -D.</summary>
    public static bool IsNotFullyMerged(GitError error)
    {
        return error.Stderr.Contains(NotFullyMergedText, StringComparison.OrdinalIgnoreCase);
    }
}
