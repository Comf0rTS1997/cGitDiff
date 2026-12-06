using cGitDiff.Core.Compare;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Compare;

/// <summary>Opens Compare windows for the window it lives in; asking again for a pair a window shows now, even after its refs were edited, brings that window forward.</summary>
public sealed class CompareLauncher
{
    private readonly IWindowingService windows;
    private readonly IWorkspace workspace;
    private readonly IHistoryLogService logs;
    private readonly CompareWindowRegistry registry;

    public CompareLauncher(IWindowingService windows, IWorkspace workspace, IHistoryLogService logs, CompareWindowRegistry registry)
    {
        this.windows = windows;
        this.workspace = workspace;
        this.logs = logs;
        this.registry = registry;
    }

    public bool CanOpen => workspace.Repo is not null;

    public void Open(CompareSpec spec)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        string pair = CompareKey.For(repo, spec);

        if (registry.TryFind(pair, out string openKey))
        {
            if (windows.TryActivate(openKey))
            {
                return;
            }

            registry.Remove(openKey);
        }

        string windowKey = registry.Add(pair);
        windows.OpenOrActivate<CompareWindow>(windowKey, (window, provider) => Attach(window, windowKey, repo, spec));
    }

    /// <summary>Opens a window with only the first side, for the user to pick the second one in it; asking again while it waits brings it forward.</summary>
    public void OpenFrom(string from)
    {
        Open(new CompareSpec(from, string.Empty, true));
    }

    // The window is keyed once, by a key of its own, and the registry follows what it shows, so editing its refs never leaves a stale key behind.
    private void Attach(CompareWindow window, string windowKey, RepoContext repo, CompareSpec spec)
    {
        window.Start(repo, spec);
        window.SpecChanged += (_, changed) => registry.Rekey(windowKey, CompareKey.For(repo, changed));
        window.Closed += (_, _) => registry.Remove(windowKey);
    }

    /// <summary>Compares two selected commits tree to tree, older first, so the window reads as what changed from the one to the other.</summary>
    public async Task OpenCommitsAsync(GitObjectId first, GitObjectId second)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        bool secondIsOlder = await logs.IsAncestorAsync(repo, second, first, CancellationToken.None);
        (GitObjectId from, GitObjectId to) = secondIsOlder ? (second, first) : (first, second);
        Open(new CompareSpec(from.ToString(), to.ToString(), false));
    }
}
