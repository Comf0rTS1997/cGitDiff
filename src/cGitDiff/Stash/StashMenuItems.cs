using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Stash;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Stash;

/// <summary>Builds the right-click menu of one stash row.</summary>
public static class StashMenuItems
{
    public static IReadOnlyList<MenuItemModel> Build(StashEntry entry, StashActions actions)
    {
        return
        [
            Item("Show changes…", SymbolRegular.Eye24, () => actions.ShowChangesAsync(entry), false),
            MenuItemModel.Separator(),
            Item("Pop", SymbolRegular.ArrowUp24, () => actions.PopAsync(entry), false),
            Item("Apply", SymbolRegular.Copy24, () => actions.ApplyAsync(entry), false),
            Item("Branch from stash…", SymbolRegular.Branch24, () => actions.BranchAsync(entry), false),
            MenuItemModel.Separator(),
            Item("Drop…", SymbolRegular.Delete24, () => actions.DropAsync(entry), true),
        ];
    }

    private static MenuItemModel Item(string header, SymbolRegular icon, Func<Task> run, bool isDanger)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = new AsyncRelayCommand(run),
            IsDanger = isDanger,
        };
    }
}
