using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Workspace;

namespace cGitDiff.AppModes;

/// <summary>One gate per window, so bisecting in one window does not lock the others; it also tells the process which mode its worktree is in.</summary>
public sealed class AppModeGate : ObservableObject, IAppModeGate
{
    public const string BisectDisabledReason = "Not available in bisect mode";

    private readonly AppModeWorktreeRegistry? registry;
    private readonly IWorkspace? workspace;
    private AppMode mode = AppMode.Normal;

    public AppModeGate()
    {
    }

    /// <summary>The container's constructor: every mode set here is also published for the worktree the window shows.</summary>
    public AppModeGate(AppModeWorktreeRegistry registry, IWorkspace workspace)
    {
        this.registry = registry;
        this.workspace = workspace;
    }

    public event EventHandler? ModeChanged;

    public AppMode Mode => mode;

    public bool IsNormal => mode == AppMode.Normal;

    public string? DisabledReason => mode == AppMode.Bisect ? BisectDisabledReason : null;

    public void SetMode(AppMode newMode)
    {
        // Published even when this gate already has the mode, because the worktree may be a new one with the same mode.
        if (workspace?.Repo is { } repo)
        {
            registry?.Publish(repo, newMode);
        }

        if (mode == newMode)
        {
            return;
        }

        mode = newMode;
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(IsNormal));
        OnPropertyChanged(nameof(DisabledReason));
        ModeChanged?.Invoke(this, EventArgs.Empty);
    }
}
