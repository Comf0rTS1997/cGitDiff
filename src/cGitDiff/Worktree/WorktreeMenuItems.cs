using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Worktree;

/// <summary>Builds the right-click menu of one worktree row.</summary>
public static class WorktreeMenuItems
{
    private const string MainNote = "The main worktree cannot be moved, locked or removed here";
    private const string MissingNote = "The folder is missing";
    private const string LockedNote = "Unlock it first";

    public static IReadOnlyList<MenuItemModel> Build(RepoWorktreeInfo worktree, bool isCurrent, WorktreeActions actions)
    {
        var present = worktree.FolderExists;
        var items = new List<MenuItemModel>
        {
            Item("Switch to this worktree", SymbolRegular.Folder24, () => actions.SwitchToAsync(worktree.Path), present && !isCurrent),
        };

        if (!isCurrent && present)
        {
            items.Add(Item("Open in a new cGitDiff window", SymbolRegular.WindowNew24, () => actions.OpenInNewWindowAsync(worktree.Path), true));
        }

        items.Add(Sync("Reveal in File Explorer", SymbolRegular.FolderOpen24, () => actions.ShowInExplorer(worktree.Path), present));
        items.Add(Sync("Open terminal here", SymbolRegular.WindowConsole20, () => actions.OpenTerminal(worktree.Path), present));
        items.Add(MenuItemModel.Separator());
        items.AddRange(worktree.IsMain ? [MainInfo()] : ManagementItems(worktree, actions));
        return items;
    }

    private static MenuItemModel Item(string header, SymbolRegular icon, Func<Task> run, bool enabled)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = new AsyncRelayCommand(run),
            IsEnabled = enabled,
            DisabledReason = enabled ? null : MissingNote,
        };
    }

    private static MenuItemModel Sync(string header, SymbolRegular icon, Action run, bool enabled)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = new RelayCommand(run),
            IsEnabled = enabled,
            DisabledReason = enabled ? null : MissingNote,
        };
    }

    private static MenuItemModel MainInfo()
    {
        return new MenuItemModel { Header = MainNote, Icon = SymbolRegular.Info24, IsEnabled = false };
    }

    private static IEnumerable<MenuItemModel> ManagementItems(RepoWorktreeInfo worktree, WorktreeActions actions)
    {
        yield return worktree.IsLocked
            ? Item("Unlock", SymbolRegular.LockOpen24, () => actions.UnlockAsync(worktree), true)
            : Item("Lock…", SymbolRegular.LockClosed24, () => actions.LockAsync(worktree), true);
        yield return worktree.FolderExists
            ? Item("Move…", SymbolRegular.FolderArrowRight24, () => actions.MoveAsync(worktree), true)
            : Item("Repair", SymbolRegular.Wrench24, () => actions.RepairAsync(), true);
        yield return worktree.FolderExists || worktree.IsLocked
            ? Item("Remove…", SymbolRegular.Delete24, () => actions.RemoveAsync(worktree), !worktree.IsLocked) with { IsDanger = true, DisabledReason = LockedNote }
            : Item("Prune…", SymbolRegular.Delete24, () => actions.PruneAsync(), true);
    }
}
