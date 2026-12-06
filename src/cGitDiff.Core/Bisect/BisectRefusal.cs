using cGitDiff.Core.Git;

namespace cGitDiff.Core.Bisect;

/// <summary>Builds the plain errors for a bisect that cannot start or go on, in the shape every git failure already has.</summary>
internal static class BisectRefusal
{
    private const int RefusedExitCode = 1;

    public static GitError Error(string message)
    {
        return new GitError([], RefusedExitCode, message, message);
    }
}
