using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Diff;
using cGitDiff.Settings;
using cGitDiff.Workspace;

namespace cGitDiff.Changes;

/// <summary>Owns the diff of the Changes page: loads the diff of the selected file, supersedes a load in flight, and applies the hunk and line requests the diff view raises.</summary>
public sealed partial class ChangesDiffHost : ObservableObject
{
    private const string NoSelectionText = "Select a file to see its changes.";
    private const string ConflictText = "This file has conflicts. Open the conflict resolver to choose what to keep.";
    private const RepoChangeFlags IndexSideFlags = RepoChangeFlags.Index | RepoChangeFlags.State;

    private readonly IWorkspace workspace;
    private readonly ChangesOperations operations;
    private CancellationTokenSource? loading;
    private string? shownKey;
    private StatusEntry? shownEntry;
    private ChangesFileStamp? shownStamp;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? message = NoSelectionText;

    public ChangesDiffHost(
        IWorkspace workspace,
        ISettingsStore settings,
        ChangesOperations operations,
        ChangesDiffRequests requests,
        DiffViewModel diff)
    {
        this.workspace = workspace;
        this.operations = operations;
        Diff = diff;
        diff.IsStagingMode = true;
        diff.Mode = settings.Get<DiffSettings>().Mode;
        diff.StagingRequested += OnStagingRequested;
        requests.Attach(diff);
    }

    public DiffViewModel Diff { get; }

    public bool HasMessage => Message is not null;

    /// <summary>Loads the diff of the file's own side, or clears the pane when nothing diffable is selected; a newer call cancels this one.</summary>
    public async Task ShowAsync(ChangesFileItem? item)
    {
        CancelLoading();

        if (item is null)
        {
            Clear(NoSelectionText);
            return;
        }

        if (item.IsConflict)
        {
            Clear(ConflictText);
            return;
        }

        if (workspace.Repo is not { } repo)
        {
            Clear(NoSelectionText);
            return;
        }

        var source = new CancellationTokenSource();
        loading = source;
        shownKey = item.Key;
        shownEntry = item.Entry;
        shownStamp = ChangesFileStamp.Of(repo.WorktreeRoot, item.Path);
        await LoadAsync(repo, item, source.Token);
    }

    /// <summary>Reloads the diff after a repository change only when the change can have altered this file's diff, so scroll and line selection survive unrelated events.</summary>
    public Task RefreshAsync(ChangesFileItem? item, RepoChangeFlags flags)
    {
        return item is { IsConflict: false } file && ShowsCurrentDiff(file, flags) ? Task.CompletedTask : ShowAsync(item);
    }

    /// <summary>Stops loading and listening and empties the pane; the host is not disposable, so the window scope never holds on to it.</summary>
    public void Detach()
    {
        Diff.StagingRequested -= OnStagingRequested;
        CancelLoading();
        Diff.Clear();
    }

    private bool ShowsCurrentDiff(ChangesFileItem item, RepoChangeFlags flags)
    {
        if (shownKey != item.Key || shownEntry != item.Entry || HasMessage || (flags & IndexSideFlags) != 0)
        {
            return false;
        }

        if (item.Group == ChangesGroupKind.Staged || (flags & RepoChangeFlags.WorkingTree) == 0)
        {
            return true;
        }

        string? root = workspace.Repo?.WorktreeRoot;
        return root is not null && shownStamp is { } stamp && ChangesFileStamp.Of(root, item.Path) == stamp;
    }

    private async Task LoadAsync(RepoContext repo, ChangesFileItem item, CancellationToken cancellationToken)
    {
        string? oldPath = item.Group == ChangesGroupKind.Staged ? item.Entry.OriginalPath : null;
        await Diff.LoadAsync(new DiffLocation(repo, TargetOf(item.Group), item.Path, oldPath), cancellationToken);

        // A newer selection superseded this load; the pane already shows its message or diff.
        if (!cancellationToken.IsCancellationRequested)
        {
            Message = null;
        }
    }

    private void Clear(string text)
    {
        shownKey = null;
        shownEntry = null;
        shownStamp = null;
        Diff.Clear();
        Message = text;
    }

    private void CancelLoading()
    {
        CancellationTokenSource? previous = Interlocked.Exchange(ref loading, null);
        previous?.Cancel();
        previous?.Dispose();
    }

    private async void OnStagingRequested(object? sender, DiffStagingRequest request)
    {
        await operations.ApplyPatchAsync(request);
    }

    private static DiffTarget TargetOf(ChangesGroupKind group)
    {
        return group == ChangesGroupKind.Staged ? new DiffTarget.IndexVsHead() : new DiffTarget.WorkingTreeVsIndex();
    }
}
