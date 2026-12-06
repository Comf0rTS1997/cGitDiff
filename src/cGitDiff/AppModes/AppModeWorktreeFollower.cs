using cGitDiff.Core.Repo;

namespace cGitDiff.AppModes;

/// <summary>Keeps the gate of a secondary window in the mode of the worktree it shows, for as long as the window lives.</summary>
public sealed class AppModeWorktreeFollower : IDisposable
{
    private readonly AppModeWorktreeRegistry registry;
    private readonly IAppModeGate gate;
    private RepoContext? followed;

    public AppModeWorktreeFollower(AppModeWorktreeRegistry registry, IAppModeGate gate)
    {
        this.registry = registry;
        this.gate = gate;
    }

    public void Follow(RepoContext repo)
    {
        registry.Changed -= OnChanged;
        followed = repo;
        gate.SetMode(registry.ModeOf(repo));
        registry.Changed += OnChanged;
    }

    public void Dispose()
    {
        registry.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, string worktreeKey)
    {
        if (followed is { } repo && worktreeKey == AppModeWorktreeRegistry.KeyOf(repo))
        {
            gate.SetMode(registry.ModeOf(repo));
        }
    }
}
