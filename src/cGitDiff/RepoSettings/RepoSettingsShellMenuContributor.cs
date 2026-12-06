using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Menus;
using Wpf.Ui.Controls;

namespace cGitDiff.RepoSettings;

/// <summary>Adds Repository settings to the Repository section of the main menu.</summary>
public sealed class RepoSettingsShellMenuContributor : IMenuShellContributor
{
    public const int SettingsOrder = 10;

    private readonly RepoSettingsLauncher launcher;
    private readonly IAppModeGate gate;

    public RepoSettingsShellMenuContributor(RepoSettingsLauncher launcher, IAppModeGate gate)
    {
        this.launcher = launcher;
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
                Header = "Repository settings…",
                Icon = SymbolRegular.Options24,
                Command = new RelayCommand(launcher.Open),
                IsEnabled = gate.IsNormal,
                DisabledReason = gate.DisabledReason,
                Order = SettingsOrder,
            },
        ];
    }
}
