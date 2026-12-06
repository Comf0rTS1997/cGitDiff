using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.History;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Rebase;

/// <summary>Adds Interactive rebase from here to the commit menu of History and Global; it adds nothing while bisecting.</summary>
public sealed class RebaseCommitMenuContributor : IMenuCommitContributor
{
    public const string Header = "Interactive rebase from here…";

    private const int Order = 110;

    private readonly RebaseActions actions;
    private readonly IAppModeGate gate;

    public RebaseCommitMenuContributor(RebaseActions actions, IAppModeGate gate)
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

        var commit = context.SelectedCommits[0];
        MenuItemModel[] items =
        [
            new MenuItemModel
            {
                Header = Header,
                Icon = SymbolRegular.ArrowSort24,
                Command = new AsyncRelayCommand(() => actions.StartFromCommitAsync(commit)),
                Group = HistoryCommitMenu.ApplyGroup,
                Order = Order,
            },
        ];

        return items.DisabledWhileGated(gate);
    }
}
