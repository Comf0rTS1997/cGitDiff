using cGitDiff.Dialogs;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Menus;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.History;

public sealed partial class HistoryViewModel
{
    /// <summary>The store index of the selected commit, or NoCommit.</summary>
    public int SelectedCommit => selectedCommit;

    /// <summary>The store index of the commit selected with Ctrl+click for a comparison, or NoCommit.</summary>
    public int ComparedCommit => comparedCommit;

    /// <summary>The commit id of the current selection, or empty.</summary>
    public GitObjectId SelectedCommitId()
    {
        return selectedCommit >= 0 && session is not null ? session.Store.IdOf(selectedCommit) : default;
    }

    /// <summary>A click or key press on a row: selects the commit and opens the details, or jumps to Changes from the uncommitted row.</summary>
    public void SelectRow(HistoryRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        if (row.IsUncommitted)
        {
            _ = navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
            return;
        }

        if (row.CommitIndex != selectedCommit || comparedCommit >= 0 || !IsDetailsOpen)
        {
            SelectCommit(row.CommitIndex, true);
        }
    }

    /// <summary>Ctrl+click on a second row: the details pane shows what changed between the two commits.</summary>
    public void CompareWithRow(HistoryRowViewModel row)
    {
        if (row.IsUncommitted || selectedCommit < 0 || row.CommitIndex == selectedCommit || workspace.Repo is not { } repo || session is null)
        {
            return;
        }

        comparedCommit = row.CommitIndex;
        Rows.SetSelection(selectedCommit, comparedCommit);
        IsDetailsOpen = true;
        (int older, int newer) = selectedCommit > comparedCommit ? (selectedCommit, comparedCommit) : (comparedCommit, selectedCommit);
        _ = Details.ShowComparisonAsync(repo, session.Store.IdOf(older), session.Store.IdOf(newer));
    }

    public void CloseDetails()
    {
        IsDetailsOpen = false;
        Details.Clear();
    }

    /// <summary>Selects a commit by id and opens its details, loading more of the log when it is not in memory yet; false when it is not part of this view.</summary>
    public Task<bool> GoToCommitAsync(GitObjectId id)
    {
        return GoToCommitAsync(id, true);
    }

    private async Task<bool> GoToCommitAsync(GitObjectId id, bool openDetails)
    {
        HistoryLoadSession? local = session;

        if (local is null)
        {
            return false;
        }

        if (!local.Store.Contains(id) && !await local.SeekAsync(id))
        {
            toasts.Info("That commit is not part of this view.");
            return false;
        }

        if (!ReferenceEquals(session, local) || !local.Store.TryGetIndex(id, out int index))
        {
            return false;
        }

        SelectCommit(index, openDetails);
        ScrollToRowRequested?.Invoke(this, Rows.RowOfCommit(index));
        return true;
    }

    /// <summary>The commit menu of a row; right-click never selects, so the menu keeps working on what the user pointed at.</summary>
    public IReadOnlyList<MenuItemModel> BuildCommitMenu(HistoryRowViewModel row)
    {
        if (row.IsUncommitted || TargetOf(row.CommitIndex) is not { } target)
        {
            return [];
        }

        return commitMenu.Build(target, SelectionFor(row.CommitIndex), MessageOf(row), AncestorTestOfHead());
    }

    /// <summary>The ref menu of a pill from every contributor, shown disabled with the reason in bisect mode; empty for pills without a menu.</summary>
    public IReadOnlyList<MenuItemModel> BuildPillMenu(HistoryRefPill pill)
    {
        if (!pill.HasMenu || workspace.Repo is not { } repo)
        {
            return [];
        }

        var context = new MenuRefContext(repo, KindOf(pill.Kind), pill.RefName, pill.CommitId);
        IReadOnlyList<MenuItemModel> items = MenuMerger.Merge(refMenuContributors.SelectMany(contributor => contributor.GetItems(context)));
        return items.DisabledWhileGated(Gate);
    }

    /// <summary>The selected commit as an action target, for the palette commands that work on it.</summary>
    public HistoryCommitTarget? SelectedTarget()
    {
        return selectedCommit < 0 ? null : TargetOf(selectedCommit);
    }

    /// <summary>Asks for a commit id or ref and selects that commit; the palette offers it as Go to commit.</summary>
    public async Task PromptGoToCommitAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var request = new PromptDialogRequest("Go to commit", "Commit id, branch or tag", string.Empty, "Go", text => text.Trim().Length == 0 ? "Enter a commit id, branch or tag." : null);
        string? text = await dialogs.PromptTextAsync(request);

        if (text is null)
        {
            return;
        }

        GitObjectId? id = await logs.ResolveAsync(repo, text.Trim(), lifetime.Token);

        if (id is null)
        {
            toasts.Warning($"No commit found for {text.Trim()}.");
            return;
        }

        await GoToCommitAsync(id.Value);
    }

    /// <summary>Checks out the commit of a double-clicked row, as the demo does.</summary>
    public Task CheckoutRowAsync(HistoryRowViewModel row)
    {
        return !row.IsUncommitted && Gate.IsNormal && TargetOf(row.CommitIndex) is { } target
            ? actions.CheckoutAsync(target)
            : Task.CompletedTask;
    }

    private void SelectCommit(int commitIndex, bool openDetails)
    {
        if (workspace.Repo is not { } repo || session is null)
        {
            return;
        }

        selectedCommit = commitIndex;
        comparedCommit = HistoryRowViewModel.NoCommit;
        Rows.SetSelection(selectedCommit, comparedCommit);

        if (!openDetails)
        {
            return;
        }

        IsDetailsOpen = true;
        _ = Details.ShowCommitAsync(repo, session.Store.IdOf(commitIndex));
    }

    private void GoToAfterLoad(GitObjectId id, bool openDetails)
    {
        pendingGoTo = id;
        pendingGoToOpensDetails = openDetails;
    }

    private void KeepSelectionAcrossReload()
    {
        GoToAfterLoad(SelectedCommitId(), IsDetailsOpen);
    }

    private GoToTarget TakePendingGoTo()
    {
        var target = new GoToTarget(pendingGoTo, pendingGoToOpensDetails);
        GoToAfterLoad(default, true);
        return target;
    }

    private async Task ApplyGoToAsync(HistoryLoadSession local, GoToTarget target)
    {
        if (!target.Id.IsEmpty && ReferenceEquals(session, local))
        {
            await GoToCommitAsync(target.Id, target.OpensDetails);
        }
    }

    /// <summary>The commit a load selects once its first page is in; each load owns its own, so a superseded load cannot leak one into the next.</summary>
    private readonly record struct GoToTarget(GitObjectId Id, bool OpensDetails);

    /// <summary>Answers from the loaded commits; null in a filtered view, where the store holds no parent links to walk.</summary>
    private Func<GitObjectId, bool>? AncestorTestOfHead()
    {
        GitObjectId head = repoInfo.Refs.HeadId;

        if (session is null || IsFiltered || head.IsEmpty)
        {
            return null;
        }

        HistoryCommitStore store = session.Store;
        return commit => store.IsAncestorOrSelf(commit, head) != HistoryAncestry.No;
    }

    private HistoryCommitTarget? TargetOf(int commitIndex)
    {
        if (workspace.Repo is not { } repo || session is null)
        {
            return null;
        }

        HistoryCommitStore store = session.Store;
        return new HistoryCommitTarget(repo, store.IdOf(commitIndex), store.SubjectOf(commitIndex), store.ParentCountOf(commitIndex) > 1, repoInfo.Refs, repoInfo.Remote);
    }

    private IReadOnlyList<GitObjectId> SelectionFor(int commitIndex)
    {
        if (session is null)
        {
            return [];
        }

        bool inSelection = commitIndex == selectedCommit || commitIndex == comparedCommit;

        if (!inSelection)
        {
            return [session.Store.IdOf(commitIndex)];
        }

        return comparedCommit < 0
            ? [session.Store.IdOf(selectedCommit)]
            : [session.Store.IdOf(selectedCommit), session.Store.IdOf(comparedCommit)];
    }

    private string MessageOf(HistoryRowViewModel row)
    {
        return Details.CommitId == row.Id && Details.Body.Length > 0 ? $"{row.Subject}{Environment.NewLine}{Environment.NewLine}{Details.Body}" : row.Subject;
    }

    private static MenuRefKind KindOf(HistoryRefPillKind kind)
    {
        return kind switch
        {
            HistoryRefPillKind.RemoteBranch => MenuRefKind.RemoteBranch,
            HistoryRefPillKind.Tag => MenuRefKind.Tag,
            _ => MenuRefKind.LocalBranch,
        };
    }

    private void OnDetailsCloseRequested(object? sender, EventArgs e)
    {
        CloseDetails();
    }

    private void OnDetailsOpenInWindowRequested(object? sender, EventArgs e)
    {
        if (Details.Repo is not { } repo)
        {
            return;
        }

        if (Details.IsComparison)
        {
            HistoryCommitWindow.OpenComparison(windows, repo, Details.ComparisonFrom, Details.ComparisonTo);
            return;
        }

        HistoryCommitWindow.OpenCommit(windows, repo, Details.CommitId);
    }

    private void OnDetailsClearComparisonRequested(object? sender, EventArgs e)
    {
        if (selectedCommit >= 0)
        {
            SelectCommit(selectedCommit, true);
        }
    }

    private void OnDetailsParentRequested(object? sender, GitObjectId parent)
    {
        _ = GoToCommitAsync(parent);
    }
}
