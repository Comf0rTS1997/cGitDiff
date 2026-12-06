using cGitDiff.AppModes;
using cGitDiff.Core.Compare;
using cGitDiff.Menus;
using cGitDiff.Picker;
using cGitDiff.Workspace;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace cGitDiff.Compare;

/// <summary>Adds "Compare with current" and "Compare…" to the menu of a branch or remote branch, in the picker rows and on the History pills alike.</summary>
public sealed class CompareRefMenuContributor : IMenuRefContributor
{
    private const string CurrentRevision = "HEAD";

    private readonly CompareLauncher launcher;
    private readonly IWorkspace workspace;
    private readonly IAppModeGate gate;

    public CompareRefMenuContributor(CompareLauncher launcher, IWorkspace workspace, IAppModeGate gate)
    {
        this.launcher = launcher;
        this.workspace = workspace;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuRefContext context)
    {
        if (context.Kind == MenuRefKind.Tag || workspace.Repo is null)
        {
            return [];
        }

        MenuItemModel[] items =
        [
            new MenuItemModel
            {
                Header = "Compare with current",
                Icon = SymbolRegular.ArrowSwap24,
                Command = new RelayCommand(() => launcher.Open(new CompareSpec(context.Name, CurrentRevision, true))),
                Group = PickerRefMenuGroups.Integrate,
                Order = PickerRefMenuGroups.CompareWithCurrentOrder,
            },
            new MenuItemModel
            {
                Header = "Compare…",
                Icon = SymbolRegular.BranchCompare24,
                Command = new RelayCommand(() => launcher.OpenFrom(context.Name)),
                Group = PickerRefMenuGroups.Integrate,
                Order = PickerRefMenuGroups.ComparePickOrder,
            },
        ];

        return items.DisabledWhileGated(gate);
    }
}
