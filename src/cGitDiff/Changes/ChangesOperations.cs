using System.IO;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Status;
using cGitDiff.Dialogs;
using cGitDiff.Diff;
using cGitDiff.Operations;
using cGitDiff.Safety;
using cGitDiff.Stash;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Changes;

/// <summary>Everything the Changes page and its palette commands do to the index, the working tree and the stash, each through the operation runner so failures reach the user.</summary>
public sealed class ChangesOperations
{
    private const RepoChangeFlags FilesChanged = RepoChangeFlags.Index | RepoChangeFlags.WorkingTree;
    private const string CancelText = "Cancel";
    private const int MaxListedFiles = 200;
    private static readonly StagingCleanOptions UntrackedOnly = new(true, false);

    private readonly IWorkspace workspace;
    private readonly IStagingService staging;
    private readonly StashActions stashActions;
    private readonly IStatusService status;
    private readonly IOperationRunner runner;
    private readonly ISafetyGuard safety;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;

    public ChangesOperations(
        IWorkspace workspace,
        IStagingService staging,
        StashActions stashActions,
        IStatusService status,
        IOperationRunner runner,
        ISafetyGuard safety,
        IDialogService dialogs,
        IToastService toasts)
    {
        this.workspace = workspace;
        this.staging = staging;
        this.stashActions = stashActions;
        this.status = status;
        this.runner = runner;
        this.safety = safety;
        this.dialogs = dialogs;
        this.toasts = toasts;
    }

    public async Task StageAsync(IReadOnlyList<StatusEntry> entries)
    {
        IReadOnlyList<string> paths = PathsOf(entries, false);
        await RunAsync("Stage", FilesChanged, (repo, ct) => staging.StageAsync(repo, paths, ct));
    }

    public async Task UnstageAsync(IReadOnlyList<StatusEntry> entries)
    {
        IReadOnlyList<string> paths = PathsOf(entries, true);
        await RunAsync("Unstage", FilesChanged, (repo, ct) => staging.UnstageAsync(repo, paths, ct));
    }

    public Task StageAllAsync()
    {
        return RunAsync("Stage all", FilesChanged, (repo, ct) => staging.StageAllAsync(repo, ct));
    }

    public Task UnstageAllAsync()
    {
        return RunAsync("Unstage all", FilesChanged, (repo, ct) => staging.UnstageAllAsync(repo, ct));
    }

    public async Task DiscardAsync(IReadOnlyList<StatusEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        bool onlyUntracked = entries.All(entry => entry.IsUntracked);
        string title = onlyUntracked ? "Delete untracked files?" : "Discard changes?";
        string consequence = onlyUntracked
            ? $"{Files(entries.Count)} will be deleted. This cannot be undone."
            : $"{Files(entries.Count)} lose their unstaged changes, and untracked ones are deleted. This cannot be undone.";
        string confirm = onlyUntracked ? "Delete" : "Discard";
        var request = new DangerDialogRequest(title, consequence, confirm, CancelText) { Items = Listed(entries.Select(entry => entry.Path).ToList()) };

        if (!await safety.ConfirmDestructiveAsync(SafetyAction.Discard, request))
        {
            return;
        }

        IReadOnlyList<string> paths = PathsOf(entries, false);
        await RunAsync("Discard changes", FilesChanged, (repo, ct) => staging.DiscardAsync(repo, paths, ct));
    }

    public async Task DiscardAllUnstagedAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        StatusWorkingTree? current = await TryReadAsync("Cannot read the changes", () => status.GetStatusAsync(repo, StatusUntrackedMode.No, CancellationToken.None));

        if (current is null)
        {
            return;
        }

        List<string> files = [.. current.Entries.Where(entry => entry.IsUnstaged).Select(entry => entry.Path)];

        if (files.Count == 0)
        {
            toasts.Info("No tracked changes to discard.");
            return;
        }

        var request = new DangerDialogRequest(
            "Discard all unstaged changes?",
            $"{Files(files.Count)} go back to their staged or committed version. This cannot be undone.",
            "Discard all",
            CancelText) { Items = Listed(files) };

        if (await safety.ConfirmDestructiveAsync(SafetyAction.Discard, request))
        {
            await RunAsync("Discard all unstaged changes", FilesChanged, (r, ct) => staging.DiscardAllUnstagedAsync(r, ct));
        }
    }

    public async Task CleanUntrackedAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        IReadOnlyList<string>? preview = await TryReadAsync("Cannot list the untracked files", () => staging.PreviewCleanAsync(repo, UntrackedOnly, CancellationToken.None));

        if (preview is null)
        {
            return;
        }

        if (preview.Count == 0)
        {
            toasts.Info("No untracked files.");
            return;
        }

        var request = new DangerDialogRequest(
            "Delete untracked files?",
            $"Dry run: git clean would delete {Files(preview.Count)}. This cannot be undone.",
            $"Delete {Files(preview.Count)}",
            CancelText) { Items = Listed(preview) };

        if (await safety.ConfirmDestructiveAsync(SafetyAction.Clean, request))
        {
            await RunAsync("Delete untracked files", FilesChanged, (r, ct) => staging.CleanAsync(r, preview, UntrackedOnly, ct));
        }
    }

    public async Task StashPathsAsync(IReadOnlyList<StatusEntry> entries)
    {
        IReadOnlyList<string> paths = PathsOf(entries, true);
        var request = new StashPushRequest(null, true, false, false, paths);
        await stashActions.StashAsync("Stash files", request);
    }

    public Task StashAllAsync()
    {
        var request = new StashPushRequest(null, true, false, false, []);
        return stashActions.StashAsync("Stash all changes", request);
    }

    public Task StashUnstagedAsync()
    {
        var request = new StashPushRequest(null, true, true, false, []);
        return stashActions.StashAsync("Stash unstaged changes", request);
    }

    public async Task StashStagedAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        StatusWorkingTree? current = await TryReadAsync("Cannot read the changes", () => status.GetStatusAsync(repo, StatusUntrackedMode.No, CancellationToken.None));

        if (current is null)
        {
            return;
        }

        List<string> mixed = [.. current.Entries.Where(entry => entry.IsStaged && entry.IsUnstaged).Select(entry => entry.Path)];

        if (mixed.Count > 0)
        {
            string message = "These files also have unstaged changes, so their staged part cannot be stashed on its own. Stage or stash them whole:"
                + Environment.NewLine + string.Join(Environment.NewLine, Listed(mixed));
            await dialogs.ShowErrorAsync(new ErrorDialogRequest("Cannot stash staged changes", message, null));
            return;
        }

        var request = new StashPushRequest(null, false, false, true, []);
        await stashActions.StashAsync("Stash staged changes", request);
    }

    public async Task IgnoreAsync(string pattern, StagingIgnoreTarget target)
    {
        string fileName = target == StagingIgnoreTarget.GitIgnore ? ".gitignore" : ".git/info/exclude";
        bool added = await RunAsync("Ignore", FilesChanged, (repo, ct) => staging.AddIgnorePatternAsync(repo, pattern, target, ct));

        if (added)
        {
            toasts.Success($"Added {pattern} to {fileName}");
        }
    }

    public async Task ApplyPatchAsync(DiffStagingRequest request)
    {
        StagingPatchApplyTarget target = request.Target == DiffStagingTarget.Index ? StagingPatchApplyTarget.Index : StagingPatchApplyTarget.WorkingTree;
        await RunAsync("Apply patch", FilesChanged, (repo, ct) => staging.ApplyPatchAsync(repo, request.Patch, target, request.ApplyReverse, ct));
    }

    private async Task<T?> TryReadAsync<T>(string title, Func<Task<T>> read)
        where T : class
    {
        try
        {
            return await read();
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            await dialogs.ShowErrorAsync(ErrorDialogRequest.FromException(title, exception));
            return null;
        }
    }

    private async Task<OperationRunResult<T>?> RunValueAsync<T>(string label, RepoChangeFlags refresh, Func<RepoContext, CancellationToken, Task<T>> work)
    {
        if (workspace.Repo is not { } repo)
        {
            return null;
        }

        var request = new OperationRequest<T>(label, (_, ct) => work(repo, ct), refresh);
        return await runner.RunAsync(request);
    }

    private async Task<bool> RunAsync(string label, RepoChangeFlags refresh, Func<RepoContext, CancellationToken, Task> work)
    {
        OperationRunResult<bool>? result = await RunValueAsync(label, refresh, async (repo, ct) =>
        {
            await work(repo, ct);
            return true;
        });
        return result is { IsSuccess: true };
    }

    private static IReadOnlyList<string> PathsOf(IReadOnlyList<StatusEntry> entries, bool includeOriginals)
    {
        var paths = new List<string>(entries.Count);

        foreach (StatusEntry entry in entries)
        {
            paths.Add(entry.Path);

            if (includeOriginals && entry.OriginalPath is not null)
            {
                paths.Add(entry.OriginalPath);
            }
        }

        return paths.Distinct(StringComparer.Ordinal).ToList();
    }

    private static IReadOnlyList<string> Listed(IReadOnlyList<string> paths)
    {
        if (paths.Count <= MaxListedFiles)
        {
            return paths;
        }

        return [.. paths.Take(MaxListedFiles), $"... and {paths.Count - MaxListedFiles} more"];
    }

    private static string Files(int count)
    {
        return count == 1 ? "1 file" : $"{count} files";
    }
}
