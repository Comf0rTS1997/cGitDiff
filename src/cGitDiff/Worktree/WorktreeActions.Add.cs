using System.IO;
using cGitDiff.Core.Worktree;
using cGitDiff.Dialogs;
using cGitDiff.Picker;
using cGitDiff.Toasts;

namespace cGitDiff.Worktree;

public sealed partial class WorktreeActions
{
    private const string AddTitle = "Add worktree";
    private const string HeadRevision = "HEAD";
    private const int ShortIdLength = 7;

    public Task AddAsync()
    {
        return AddCoreAsync(WorktreeBranchMode.Existing, null, HeadRevision, null);
    }

    /// <summary>Opens the Add dialog on an existing branch, for the branch menu.</summary>
    public Task AddFromBranchAsync(string branch)
    {
        return AddCoreAsync(WorktreeBranchMode.Existing, branch, HeadRevision, null);
    }

    /// <summary>Opens the Add dialog for a new branch at the commit, for the commit menu.</summary>
    public async Task AddFromCommitAsync(string commit)
    {
        if (await ReadStartSummaryAsync(commit) is { } summary)
        {
            await AddCoreAsync(WorktreeBranchMode.New, null, commit, summary);
        }
    }

    private async Task<PickerCommitSummary?> ReadStartSummaryAsync(string commit)
    {
        if (workspace.Repo is not { } repo)
        {
            return null;
        }

        var result = await runner.RunReadAsync("Read commit", token => log.GetHeaderAsync(repo, commit, token));
        if (!result.IsSuccess)
        {
            return null;
        }

        if (result.Value is not { } header)
        {
            toasts.Error("That commit could not be found.");
            return null;
        }

        var shortId = commit.Length > ShortIdLength ? commit[..ShortIdLength] : commit;
        return new PickerCommitSummary(shortId, header.Subject, false);
    }

    private async Task AddCoreAsync(WorktreeBranchMode mode, string? branch, string startPoint, PickerCommitSummary? startSummary)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var refs = refCache.Latest;
        var all = refs?.Branches.Select(candidate => candidate.Name).ToList() ?? [];
        var free = refs?.Branches.Where(candidate => candidate.WorktreePath is null).Select(candidate => candidate.Name).Order(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        var main = monitor.Worktrees.FirstOrDefault(info => info.IsMain)?.Path ?? repo.WorktreeRoot;
        var trimmed = Path.TrimEndingDirectorySeparator(main);
        var dialog = new WorktreeAddDialogViewModel(free, all, Path.GetFileName(trimmed), Path.GetDirectoryName(trimmed) ?? trimmed, mode, branch, startPoint)
        {
            StartSummary = startSummary,
        };
        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest(AddTitle, dialog, "Create worktree", CancelText)))
        {
            return;
        }

        var request = dialog.ToRequest();
        var result = await runner.RunWriteAsync($"Add worktree {Path.GetFileName(request.Path)}", false, token => worktrees.AddAsync(repo, request, token));
        if (!result.IsSuccess)
        {
            return;
        }

        toasts.Success($"Worktree created at {request.Path}.");
        if (dialog.SwitchToIt)
        {
            await windows.FocusWorktreeAsync(workspace, request.Path);
        }
    }
}
