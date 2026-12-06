using cGitDiff.Core.Git;

namespace cGitDiff.Operations;

/// <summary>Recognizes git's refusals that a stash would fix.</summary>
public static class OperationAutostashTrigger
{
    private static readonly string[] LocalChangesPhrases =
    [
        "would be overwritten by",
        "commit your changes or stash them",
        "You have unstaged changes",
        "Your local changes",
        "cannot pull with rebase",
    ];

    public static bool IsLocalChangesRefusal(GitError error)
    {
        return LocalChangesPhrases.Any(phrase => error.Stderr.Contains(phrase, StringComparison.OrdinalIgnoreCase));
    }
}
