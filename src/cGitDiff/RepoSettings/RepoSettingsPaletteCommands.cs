using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;
using cGitDiff.Palette;

namespace cGitDiff.RepoSettings;

/// <summary>The repository settings commands of the palette; neither is available while bisecting.</summary>
public sealed class RepoSettingsPaletteCommands : IPaletteCommandSource
{
    public const string OpenId = "repoSettings.open";
    public const string AddRemoteId = "repoSettings.addRemote";
    public const string SetUpstreamId = "repoSettings.setUpstream";
    public const string UnsetUpstreamId = "repoSettings.unsetUpstream";

    private const string Category = "Repository";

    private readonly RepoSettingsLauncher launcher;
    private readonly RepoSettingsRemoteActions remoteActions;
    private readonly RepoSettingsUpstreamActions upstreamActions;

    public RepoSettingsPaletteCommands(RepoSettingsLauncher launcher, RepoSettingsRemoteActions remoteActions, RepoSettingsUpstreamActions upstreamActions)
    {
        this.launcher = launcher;
        this.remoteActions = remoteActions;
        this.upstreamActions = upstreamActions;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            Command(OpenId, "Repository settings…", SymbolRegular.Options24, new RelayCommand(launcher.Open)),
            Command(AddRemoteId, "Add remote…", SymbolRegular.CloudAdd24, new AsyncRelayCommand(remoteActions.AddPromptedAsync)),
            Command(SetUpstreamId, "Set upstream of a branch…", SymbolRegular.BranchFork24, new AsyncRelayCommand(upstreamActions.SetPromptedAsync)),
            Command(UnsetUpstreamId, "Remove upstream of a branch…", SymbolRegular.BranchFork24, new AsyncRelayCommand(upstreamActions.UnsetPromptedAsync)),
        ];
    }

    private PaletteCommand Command(string id, string title, SymbolRegular icon, ICommand command)
    {
        return new PaletteCommand(id, title, Category, command, false)
        {
            Icon = icon,
            IsAvailable = () => launcher.HasRepository,
        };
    }
}
