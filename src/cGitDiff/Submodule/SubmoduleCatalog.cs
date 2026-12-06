using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Submodule;
using cGitDiff.Workspace;

namespace cGitDiff.Submodule;

/// <summary>Remembers the submodules of the focused repository so the menu can list them without waiting for git; one per window.</summary>
public sealed class SubmoduleCatalog : IDisposable
{
    private const RepoChangeFlags WatchedChanges = RepoChangeFlags.WorkingTree | RepoChangeFlags.Index | RepoChangeFlags.Config;

    private readonly IWorkspace workspace;
    private readonly ISubmoduleService submodules;
    private CancellationTokenSource? loading;

    public SubmoduleCatalog(IWorkspace workspace, ISubmoduleService submodules)
    {
        this.workspace = workspace;
        this.submodules = submodules;
        workspace.FocusChanged += OnFocusChanged;
        workspace.RepositoryChanged += OnRepositoryChanged;
        _ = RefreshAsync();
    }

    public event EventHandler? Changed;

    public IReadOnlyList<SubmoduleInfo> Current { get; private set; } = [];

    /// <summary>Why the list could not be read, or null when it was.</summary>
    public string? Problem { get; private set; }

    public async Task RefreshAsync()
    {
        var source = new CancellationTokenSource();
        var token = source.Token;
        var previous = loading;
        loading = source;
        previous?.Cancel();
        previous?.Dispose();

        try
        {
            var repo = workspace.Repo;
            var listed = repo is null ? [] : await submodules.ListAsync(repo, token);
            token.ThrowIfCancellationRequested();
            Current = listed;
            Problem = null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (GitError error)
        {
            Current = [];
            Problem = error.Message;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        workspace.FocusChanged -= OnFocusChanged;
        workspace.RepositoryChanged -= OnRepositoryChanged;
        loading?.Cancel();
        loading?.Dispose();
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        _ = RefreshAsync();
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        if ((e.Flags & WatchedChanges) != 0)
        {
            _ = RefreshAsync();
        }
    }
}
