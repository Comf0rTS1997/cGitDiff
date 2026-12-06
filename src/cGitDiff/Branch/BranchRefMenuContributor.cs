using System.IO;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Picker;
using cGitDiff.Windowing;
using Wpf.Ui.Controls;

namespace cGitDiff.Branch;

/// <summary>Adds the branch actions to every ref menu, so the picker rows and the History ref pills show the same items.</summary>
public sealed class BranchRefMenuContributor : IMenuRefContributor
{
    private const string CurrentFallback = "HEAD";

    private readonly PickerRefCache refCache;
    private readonly BranchActions actions;
    private readonly WindowingPageAccess pages;

    public BranchRefMenuContributor(PickerRefCache refCache, BranchActions actions, WindowingPageAccess pages)
    {
        this.refCache = refCache;
        this.actions = actions;
        this.pages = pages;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuRefContext context)
    {
        return context.Kind switch
        {
            MenuRefKind.LocalBranch => LocalItems(context),
            MenuRefKind.RemoteBranch => RemoteItems(context),
            _ => [],
        };
    }

    private static MenuItemModel Item(string header, SymbolRegular icon, string group, int order, Func<Task> run)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = new AsyncRelayCommand(run),
            Group = group,
            Order = order,
        };
    }

    private IReadOnlyList<MenuItemModel> LocalItems(MenuRefContext context)
    {
        var name = context.Name;
        var refs = refCache.Latest;
        var current = refs?.Head.BranchName;
        var info = refs?.Branches.FirstOrDefault(branch => branch.Name == name);
        var isHere = name == current;
        var elsewhere = isHere ? null : info?.WorktreePath;
        var target = current ?? CurrentFallback;

        List<MenuItemModel> items =
        [
            elsewhere is not null
                ? Item($"Switch to worktree {Path.GetFileName(Path.TrimEndingDirectorySeparator(elsewhere))}", SymbolRegular.Folder24, PickerRefMenuGroups.Switch, PickerRefMenuGroups.CheckoutOrder, () => actions.SwitchToWorktreeAsync(elsewhere))
                : Item("Checkout", SymbolRegular.Checkmark24, PickerRefMenuGroups.Switch, PickerRefMenuGroups.CheckoutOrder, () => actions.CheckoutAsync(name)) with { IsEnabled = !isHere },
            Item("New branch from here…", SymbolRegular.Add24, PickerRefMenuGroups.Switch, PickerRefMenuGroups.NewBranchOrder, () => actions.NewBranchAsync(name)),
            Item($"Merge {name} into {target}…", SymbolRegular.BranchFork24, PickerRefMenuGroups.Integrate, PickerRefMenuGroups.MergeOrder, () => actions.MergeIntoCurrentAsync(name)) with { IsEnabled = !isHere },
            Item($"Rebase {target} onto {name}…", SymbolRegular.ArrowRepeatAll24, PickerRefMenuGroups.Integrate, PickerRefMenuGroups.RebaseOrder, () => actions.RebaseCurrentOntoAsync(name)) with { IsEnabled = !isHere && current is not null },
            Item("Push", SymbolRegular.ArrowUpload24, PickerRefMenuGroups.Share, PickerRefMenuGroups.PushOrder, () => actions.PushAsync(name)),
            Item("Rename…", SymbolRegular.Rename24, PickerRefMenuGroups.Share, PickerRefMenuGroups.RenameOrder, () => actions.RenameAsync(name)),
        ];

        // The History page is the main window's, which a standalone window must not change.
        if (pages.CanOpenPages)
        {
            items.Add(Item("Show in history", SymbolRegular.History24, PickerRefMenuGroups.Share, PickerRefMenuGroups.ShowInHistoryOrder, () => actions.ShowInHistoryAsync(name)));
        }

        items.Add(DeleteItem(name, info));
        return items;
    }

    private IReadOnlyList<MenuItemModel> RemoteItems(MenuRefContext context)
    {
        var name = context.Name;
        var current = refCache.Latest?.Head.BranchName;
        var target = current ?? CurrentFallback;

        List<MenuItemModel> items =
        [
            Item("Checkout and track", SymbolRegular.Branch24, PickerRefMenuGroups.Switch, PickerRefMenuGroups.CheckoutOrder, () => actions.CheckoutRemoteAsync(name)),
            Item("New branch from here…", SymbolRegular.Add24, PickerRefMenuGroups.Switch, PickerRefMenuGroups.NewBranchOrder, () => actions.NewBranchAsync(name)),
            Item($"Merge into {target}…", SymbolRegular.BranchFork24, PickerRefMenuGroups.Integrate, PickerRefMenuGroups.MergeOrder, () => actions.MergeIntoCurrentAsync(name)),
            Item($"Rebase {target} onto {name}…", SymbolRegular.ArrowRepeatAll24, PickerRefMenuGroups.Integrate, PickerRefMenuGroups.RebaseOrder, () => actions.RebaseCurrentOntoAsync(name)) with { IsEnabled = current is not null },
        ];

        if (pages.CanOpenPages)
        {
            items.Add(Item("Show in history", SymbolRegular.History24, PickerRefMenuGroups.Share, PickerRefMenuGroups.ShowInHistoryOrder, () => actions.ShowInHistoryAsync(name)));
        }

        items.Add(Item("Delete on server…", SymbolRegular.Delete24, PickerRefMenuGroups.Remove, PickerRefMenuGroups.DeleteOrder, () => actions.DeleteRemoteAsync(name)) with { IsDanger = true });
        return items;
    }

    private MenuItemModel DeleteItem(string name, LocalBranchInfo? info)
    {
        var checkedOutIn = info?.WorktreePath;
        var item = Item("Delete…", SymbolRegular.Delete24, PickerRefMenuGroups.Remove, PickerRefMenuGroups.DeleteOrder, () => actions.DeleteAsync(name));
        return item with
        {
            IsDanger = true,
            IsEnabled = checkedOutIn is null,
            DisabledReason = checkedOutIn is null ? null : $"Checked out in {checkedOutIn}",
        };
    }
}
