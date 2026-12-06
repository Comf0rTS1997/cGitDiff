using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.Patch;

/// <summary>Adds Apply patch to the Repository section of the main menu.</summary>
public sealed class PatchShellMenuContributor : IMenuShellContributor
{
    public const int ApplyOrder = 20;

    private readonly PatchActions actions;
    private readonly IAppModeGate gate;

    public PatchShellMenuContributor(PatchActions actions, IAppModeGate gate)
    {
        this.actions = actions;
        this.gate = gate;
    }

    public IReadOnlyList<MenuItemModel> GetItems(MenuShellContext context)
    {
        if (context.Repo is null)
        {
            return [];
        }

        return
        [
            new MenuItemModel
            {
                Header = "Apply patch…",
                Icon = SymbolRegular.DocumentArrowRight24,
                Command = new AsyncRelayCommand(actions.ApplyPatchAsync),
                IsEnabled = gate.IsNormal,
                DisabledReason = gate.DisabledReason,
                Order = ApplyOrder,
            },
        ];
    }
}
