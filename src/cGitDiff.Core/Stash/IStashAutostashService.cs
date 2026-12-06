using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Stash;

/// <summary>Stashes local changes around an action and restores them afterwards.</summary>
public interface IStashAutostashService
{
    /// <summary>Stashes including untracked files, runs the action, then pops the stash; a pop that fails or conflicts, or a stash that went missing, throws a GitError that says so.</summary>
    Task<StashAutostashOutcome> StashAroundAsync(RepoContext repo, Func<Task> action, CancellationToken cancellationToken);

    /// <summary>Pops an autostash that was kept while an operation was stopped, once that operation is over; the outcome is NothingToStash when none was kept, and a pop that fails or conflicts throws a GitError that says so.</summary>
    Task<StashAutostashOutcome> RestoreKeptAsync(RepoContext repo);
}
