using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Menus;
using cGitDiff.Picker;
using Wpf.Ui.Controls;

namespace cGitDiff.Branch;

/// <summary>Adds Create branch here to the commit menu of History and Global.</summary>
public sealed class BranchCommitMenuContributor : IMenuCommitContributor
{
    private readonly BranchActions actions;
    private readonly IAppModeGate gate;

    public BranchCommitMenuContributor(BranchActions actions, IAppModeGate gate)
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
                Header = "Create branch here…",
                Icon = SymbolRegular.Branch24,
                Command = new AsyncRelayCommand(() => actions.NewBranchAsync(commit)),
                Group = PickerCommitMenuGroups.Create,
                Order = PickerCommitMenuGroups.CreateBranchOrder,
            },
        ];

        return items.DisabledWhileGated(gate);
    }
}
