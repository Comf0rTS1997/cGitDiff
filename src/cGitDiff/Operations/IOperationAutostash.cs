using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Operations;

/// <summary>Stashes local changes around an action and restores them afterwards; the shell plugs the stash service in here.</summary>
public interface IOperationAutostash
{
    bool IsAvailable { get; }

    /// <summary>Stashes including untracked files, runs the action, then pops the stash; says whether the stash was restored or kept because the action left an operation unfinished.</summary>
    Task<StashAutostashOutcome> RunAroundAsync(RepoContext repo, Func<Task> action, CancellationToken cancellationToken);
}
