using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.RepoSettings;

/// <summary>Opens the repository settings window of the focused repository, or brings the open one forward.</summary>
public sealed class RepoSettingsLauncher
{
    private readonly IWorkspace workspace;
    private readonly IWindowingService windows;

    public RepoSettingsLauncher(IWorkspace workspace, IWindowingService windows)
    {
        this.workspace = workspace;
        this.windows = windows;
    }

    public bool HasRepository => workspace.Repo is not null;

    public void Open()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        windows.OpenOrActivate<RepoSettingsWindow>(WindowingKeys.RepoSettingsFor(repo.CommonDir), (window, _) => window.Start(repo));
    }
}
