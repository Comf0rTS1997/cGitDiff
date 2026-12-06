using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Menus;
using cGitDiff.Picker;
using Wpf.Ui.Controls;

namespace cGitDiff.Worktree;

/// <summary>Adds New worktree here to the commit menu of History and Global.</summary>
public sealed class WorktreeCommitMenuContributor : IMenuCommitContributor
{
    private readonly WorktreeActions actions;
    private readonly IAppModeGate gate;

    public WorktreeCommitMenuContributor(WorktreeActions actions, IAppModeGate gate)
    {
        this.actions = actions;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuCommitContext context)
    {
        if (context.SelectedCommits.Count != 1)
        {
            return [];
        }

        var commit = context.SelectedCommits[0].ToString();
        MenuItemModel[] items =
        [
            new MenuItemModel
            {
                Header = "New worktree here…",
                Icon = SymbolRegular.Folder24,
                Command = new AsyncRelayCommand(() => actions.AddFromCommitAsync(commit)),
                Group = PickerCommitMenuGroups.Create,
                Order = PickerCommitMenuGroups.CreateWorktreeOrder,
            },
        ];

        return items.DisabledWhileGated(gate);
    }
}
