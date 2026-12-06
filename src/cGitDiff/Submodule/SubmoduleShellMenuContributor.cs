using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Submodule;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Submodule;

/// <summary>Lists the submodules in the Repository section of the main menu, each with Open and Update.</summary>
public sealed class SubmoduleShellMenuContributor : IMenuShellContributor
{
    public const int SubmodulesOrder = 30;

    private const string NotInitializedReason = "Initialize it first.";

    private readonly SubmoduleCatalog catalog;
    private readonly SubmoduleActions actions;
    private readonly IAppModeGate gate;

    public SubmoduleShellMenuContributor(SubmoduleCatalog catalog, SubmoduleActions actions, IAppModeGate gate)
    {
        this.catalog = catalog;
        this.actions = actions;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuShellContext context)
    {
        if (context.Repo is null || catalog.Current.Count == 0)
        {
            return [];
        }

        var entries = catalog.Current.Select(SubmoduleEntry).ToList();
        entries.Add(MenuItemModel.Separator());
        entries.Add(new MenuItemModel
        {
            Header = "Initialize and update all",
            Icon = SymbolRegular.ArrowSync24,
            Command = new AsyncRelayCommand(() => actions.UpdateAsync(null, true)),
            IsEnabled = gate.IsNormal,
            DisabledReason = gate.DisabledReason,
        });
        return
        [
            MenuItemModel.Submenu("Submodules", entries) with
            {
                Icon = SymbolRegular.Folder24,
                IsEnabled = gate.IsNormal,
                DisabledReason = gate.DisabledReason,
                Order = SubmodulesOrder,
            },
        ];
    }

    public static string DescribeState(SubmoduleState state)
    {
        return state switch
        {
            SubmoduleState.NotInitialized => "not initialized",
            SubmoduleState.ModifiedCommit => "other commit checked out",
            SubmoduleState.Conflicted => "merge conflict",
            _ => string.Empty,
        };
    }

    private MenuItemModel SubmoduleEntry(SubmoduleInfo submodule)
    {
        var state = DescribeState(submodule.State);
        var header = state.Length == 0 ? submodule.RelativePath : $"{submodule.RelativePath} ({state})";
        var children = new List<MenuItemModel>
        {
            new()
            {
                Header = "Open",
                Icon = SymbolRegular.FolderOpen24,
                Command = new AsyncRelayCommand(() => actions.OpenAsync(submodule)),
                IsEnabled = gate.IsNormal && submodule.IsInitialized,
                DisabledReason = !gate.IsNormal ? gate.DisabledReason : submodule.IsInitialized ? null : NotInitializedReason,
            },
            new()
            {
                Header = submodule.IsInitialized ? "Update" : "Initialize and update",
                Icon = SymbolRegular.ArrowSync24,
                Command = new AsyncRelayCommand(() => actions.UpdateAsync(submodule, true)),
                IsEnabled = gate.IsNormal,
                DisabledReason = gate.DisabledReason,
            },
        };
        return MenuItemModel.Submenu(header, children) with { Icon = SymbolRegular.Folder24, IsEnabled = gate.IsNormal, DisabledReason = gate.DisabledReason };
    }
}
