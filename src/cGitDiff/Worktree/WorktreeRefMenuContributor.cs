using CommunityToolkit.Mvvm.Input;
using cGitDiff.Branch;
using cGitDiff.Menus;
using cGitDiff.Picker;
using Wpf.Ui.Controls;

namespace cGitDiff.Worktree;

/// <summary>Adds New worktree from this branch to the branch and remote ref menus of the picker and the History ref pills.</summary>
public sealed class WorktreeRefMenuContributor : IMenuRefContributor
{
    private readonly PickerRefCache refCache;
    private readonly WorktreeActions actions;
    private readonly BranchActions branches;

    public WorktreeRefMenuContributor(PickerRefCache refCache, WorktreeActions actions, BranchActions branches)
    {
        this.refCache = refCache;
        this.actions = actions;
        this.branches = branches;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuRefContext context)
    {
        var name = context.Name;
        return context.Kind switch
        {
            MenuRefKind.LocalBranch => [NewWorktreeItem(refCache.Latest?.Branches.FirstOrDefault(branch => branch.Name == name)?.WorktreePath, () => actions.AddFromBranchAsync(name))],
            MenuRefKind.RemoteBranch => [NewWorktreeItem(branches.TrackingBranchOf(name)?.WorktreePath, () => AddFromRemoteAsync(name))],
            _ => [],
        };
    }

    private static MenuItemModel NewWorktreeItem(string? checkedOutIn, Func<Task> run)
    {
        return new MenuItemModel
        {
            Header = "New worktree from this branch…",
            Icon = SymbolRegular.Folder24,
            Command = new AsyncRelayCommand(run),
            IsEnabled = checkedOutIn is null,
            DisabledReason = checkedOutIn is null ? null : $"Already checked out in {checkedOutIn}",
            Group = PickerRefMenuGroups.Switch,
            Order = PickerRefMenuGroups.NewWorktreeOrder,
        };
    }

    // git allows a branch in one worktree only, so the remote branch needs a local branch of its own first.
    private async Task AddFromRemoteAsync(string remoteBranch)
    {
        if (await branches.EnsureLocalAsync(remoteBranch) is { } local)
        {
            await actions.AddFromBranchAsync(local);
        }
    }
}
