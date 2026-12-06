using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Rebase;

/// <summary>Starts `git rebase -i` with the app as git's editors, so the todo list and the messages are edited in the running app, and carries on with the same editors after it stopped.</summary>
public interface IRebaseInteractiveService
{
    /// <summary>Runs the rebase until it finishes or stops; the responder is asked for the todo list and for messages while git waits.</summary>
    Task<InteractiveRebaseResult> StartAsync(RepoContext repo, RebaseBase target, IRebaseEditorResponder responder, CancellationToken cancellationToken);

    /// <summary>Continues the stopped interactive rebase; the reword messages typed before the stop are still answered, and a squash message is asked for.</summary>
    Task<InteractiveRebaseResult> ContinueAsync(RepoContext repo, IRebaseEditorResponder responder, CancellationToken cancellationToken);

    /// <summary>Skips the commit the stopped interactive rebase is at, then carries on with the same editors.</summary>
    Task<InteractiveRebaseResult> SkipAsync(RepoContext repo, IRebaseEditorResponder responder, CancellationToken cancellationToken);

    /// <summary>True when the worktree is in the middle of a rebase that was started with -i.</summary>
    bool IsInteractive(RepoContext repo);

    /// <summary>How many commits the rebase would replay.</summary>
    Task<int> CountCommitsAsync(RepoContext repo, RebaseBase target, CancellationToken cancellationToken);

    /// <summary>The full message of a commit, for a reword row.</summary>
    Task<string> ReadMessageAsync(RepoContext repo, string commitId, CancellationToken cancellationToken);
}

/// <summary>How the interactive rebase ended; WasCancelled means the user closed the todo list or a message and git stopped.</summary>
public sealed record InteractiveRebaseResult(MergeOperationOutcome Outcome, bool WasCancelled);
