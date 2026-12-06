using cGitDiff.Core.Merge;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Platform;

namespace cGitDiff.Rebase;

/// <summary>Continues or skips a stopped operation; a rebase started with -i keeps the app as its editors, so the reword messages typed before the stop still apply and a squash message is asked for.</summary>
public sealed class RebaseContinuation : IRebaseContinuation
{
    private readonly IRebaseInteractiveService rebases;
    private readonly IMergeService merges;
    private readonly IRebaseTodoService todos;
    private readonly IDialogService dialogs;
    private readonly IPlatformUiDispatcher dispatcher;

    public RebaseContinuation(IRebaseInteractiveService rebases, IMergeService merges, IRebaseTodoService todos, IDialogService dialogs, IPlatformUiDispatcher dispatcher)
    {
        this.rebases = rebases;
        this.merges = merges;
        this.todos = todos;
        this.dialogs = dialogs;
        this.dispatcher = dispatcher;
    }

    public async Task<MergeOperationOutcome> ContinueAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        if (!UsesEditors(repo, kind))
        {
            return await merges.ContinueAsync(repo, kind, cancellationToken);
        }

        return Outcome(await rebases.ContinueAsync(repo, Responder(repo, cancellationToken), cancellationToken));
    }

    public async Task<MergeOperationOutcome> SkipAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        if (!UsesEditors(repo, kind))
        {
            return await merges.SkipAsync(repo, kind, cancellationToken);
        }

        return Outcome(await rebases.SkipAsync(repo, Responder(repo, cancellationToken), cancellationToken));
    }

    /// <summary>A message the user cancelled leaves the rebase where it stopped, which the caller reports as stopped.</summary>
    private static MergeOperationOutcome Outcome(InteractiveRebaseResult result)
    {
        return result.WasCancelled ? MergeOperationOutcome.Stopped : result.Outcome;
    }

    private bool UsesEditors(RepoContext repo, RepoStateKind kind)
    {
        return kind == RepoStateKind.Rebase && rebases.IsInteractive(repo);
    }

    private RebaseDialogResponder Responder(RepoContext repo, CancellationToken cancellationToken)
    {
        return new RebaseDialogResponder(dialogs, dispatcher, todos, id => rebases.ReadMessageAsync(repo, id, cancellationToken), RebaseDialogResponder.DefaultTitle);
    }
}
