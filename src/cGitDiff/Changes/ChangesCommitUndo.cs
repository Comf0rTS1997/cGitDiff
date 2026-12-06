using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Undo;
using cGitDiff.Reflog;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Changes;

/// <summary>The Undo button of the toast after a commit, which checks when it is clicked that the commit is still the last thing that happened.</summary>
public sealed class ChangesCommitUndo
{
    private const string UndoLabel = "Undo";
    private const string NotUndone = "so the commit was not undone.";
    private const int ShortIdLength = 7;

    private readonly IWorkspace workspace;
    private readonly RepoStateReader stateReader;
    private readonly IRepoRefService refService;
    private readonly IUndoService undoService;
    private readonly ReflogUndoActions actions;
    private readonly IToastService toasts;

    public ChangesCommitUndo(IWorkspace workspace, RepoStateReader stateReader, IRepoRefService refService, IUndoService undoService, ReflogUndoActions actions, IToastService toasts)
    {
        this.workspace = workspace;
        this.stateReader = stateReader;
        this.refService = refService;
        this.undoService = undoService;
        this.actions = actions;
        this.toasts = toasts;
    }

    public ToastAction ActionFor(RepoContext repo, GitObjectId committed)
    {
        var command = new AsyncRelayCommand(() => UndoAsync(repo, committed));
        return new ToastAction(UndoLabel, () => command.Execute(null));
    }

    /// <summary>Undoes the commit through the reflog undo when it is still the last operation, and says why not otherwise.</summary>
    public async Task UndoAsync(RepoContext repo, GitObjectId committed)
    {
        string? reason;

        try
        {
            reason = await WhyNotAsync(repo, committed);
        }
        catch (GitError error)
        {
            toasts.Error($"The commit could not be checked, {NotUndone} {error.Message}");
            return;
        }

        if (reason is not null)
        {
            toasts.Info(reason);
            return;
        }

        await actions.UndoLastAsync();
    }

    private async Task<string?> WhyNotAsync(RepoContext repo, GitObjectId committed)
    {
        if (workspace.Repo is not { } current || current.WorktreeRoot != repo.WorktreeRoot)
        {
            return $"Another repository is open now, {NotUndone}";
        }

        RepoState state = await stateReader.ReadAsync(repo, CancellationToken.None);

        if (state.IsInProgress || state.IsBisecting)
        {
            return $"An operation is in progress, {NotUndone}";
        }

        RepoRefs refs = await refService.GetRefsAsync(repo, CancellationToken.None);

        if (refs.Head.Id != committed)
        {
            return $"HEAD has moved on from {committed.ToShortString(ShortIdLength)}, {NotUndone}";
        }

        UndoPlan? plan = await undoService.GetPlanAsync(repo, CancellationToken.None);
        return plan is { Kind: UndoKind.Commit or UndoKind.Amend } ? null : $"The reflog no longer shows a commit to undo, {NotUndone}";
    }
}
