using cGitDiff.Core.Repo;
using cGitDiff.Core.RepoSettings;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.RepoSettings;

/// <summary>Every remote action with its dialogs, shared by the settings window and the palette; one per window.</summary>
public sealed class RepoSettingsRemoteActions
{
    private const string CancelText = "Cancel";
    private const string AddTitle = "Add remote";
    private const string EditUrlLabel = "URL or folder";
    private const string RenameLabel = "New name";
    private const string SameNameProblem = "Enter a different name.";
    private const string SameUrlProblem = "Enter a different URL.";

    private readonly IWorkspace workspace;
    private readonly IRepoSettingsRemoteService remotes;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;

    public RepoSettingsRemoteActions(IWorkspace workspace, IRepoSettingsRemoteService remotes, IOperationRunner runner, IDialogService dialogs, IToastService toasts)
    {
        this.workspace = workspace;
        this.remotes = remotes;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
    }

    public bool HasRepository => workspace.Repo is not null;

    /// <summary>Reads the remote names first; for callers that have no list of their own, such as the palette.</summary>
    public async Task AddPromptedAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var listed = await runner.RunReadAsync("Read the remotes", cancellationToken => remotes.ListAsync(repo, cancellationToken));

        if (listed.IsSuccess)
        {
            await AddAsync(repo, [.. listed.Value!.Select(remote => remote.Name)]);
        }
    }

    public async Task<bool> AddAsync(RepoContext repo, IReadOnlyCollection<string> existingNames)
    {
        var dialog = new RepoSettingsRemoteDialogViewModel(existingNames);

        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest(AddTitle, dialog, "Add", CancelText)))
        {
            return false;
        }

        var name = dialog.Name.Trim();
        var result = await runner.RunWriteAsync($"Add remote {name}", false, cancellationToken => remotes.AddAsync(repo, name, dialog.Url.Trim(), cancellationToken));
        return Report(result.IsSuccess, $"Added the remote {name}. Fetch to download its branches.");
    }

    public async Task<bool> EditUrlAsync(RepoContext repo, RepoSettingsRemoteInfo remote)
    {
        var current = remote.FetchUrl ?? string.Empty;
        var prompt = new PromptDialogRequest($"Edit the URL of {remote.Name}", EditUrlLabel, current, "Save", text => text.Trim() == current ? SameUrlProblem : RepoSettingsRemoteRules.ValidateUrl(text));
        var url = await dialogs.PromptTextAsync(prompt);

        if (url is null)
        {
            return false;
        }

        var result = await runner.RunWriteAsync($"Edit the URL of {remote.Name}", false, cancellationToken => remotes.SetUrlAsync(repo, remote.Name, url.Trim(), cancellationToken));
        return Report(result.IsSuccess, $"{remote.Name} now points to {url.Trim()}.");
    }

    public async Task<bool> RenameAsync(RepoContext repo, RepoSettingsRemoteInfo remote, IReadOnlyCollection<string> existingNames)
    {
        var prompt = new PromptDialogRequest(
            $"Rename {remote.Name}",
            RenameLabel,
            remote.Name,
            "Rename",
            text => text == remote.Name ? SameNameProblem : RepoSettingsRemoteRules.ValidateName(text, existingNames));
        var newName = await dialogs.PromptTextAsync(prompt);

        if (newName is null)
        {
            return false;
        }

        var result = await runner.RunWriteAsync($"Rename {remote.Name}", false, cancellationToken => remotes.RenameAsync(repo, remote.Name, newName, cancellationToken));
        return Report(result.IsSuccess, $"Renamed {remote.Name} to {newName}. Branches that tracked it follow.");
    }

    public async Task<bool> PruneAsync(RepoContext repo, RepoSettingsRemoteInfo remote)
    {
        var preview = await runner.RunReadAsync($"Ask {remote.Name} which branches are gone", cancellationToken => remotes.PreviewPruneAsync(repo, remote.Name, cancellationToken));

        if (!preview.IsSuccess)
        {
            return false;
        }

        if (preview.Value!.Count == 0)
        {
            toasts.Info($"Nothing to prune: every branch of {remote.Name} still exists on the server.");
            return false;
        }

        var consequence = $"These branches no longer exist on {remote.Name}. Pruning deletes their local remote-tracking copies; nothing changes on the server.";
        var request = new DangerDialogRequest($"Prune {remote.Name}", consequence, "Prune", CancelText) { Items = preview.Value };

        if (!await dialogs.ConfirmDangerAsync(request))
        {
            return false;
        }

        var result = await runner.RunWriteAsync($"Prune {remote.Name}", false, cancellationToken => remotes.PruneAsync(repo, remote.Name, cancellationToken));
        return Report(result.IsSuccess, $"Pruned {preview.Value.Count} stale branches of {remote.Name}.");
    }

    public async Task<bool> RemoveAsync(RepoContext repo, RepoSettingsRemoteInfo remote)
    {
        var tracking = await runner.RunReadAsync($"Find the branches that track {remote.Name}", cancellationToken => remotes.GetTrackingBranchesAsync(repo, remote.Name, cancellationToken));

        if (!tracking.IsSuccess)
        {
            return false;
        }

        var consequence = tracking.Value!.Count == 0
            ? $"{remote.Name} and its remote-tracking branches are removed from this repository. The server is not touched."
            : $"{remote.Name} and its remote-tracking branches are removed from this repository. These local branches lose their upstream:";
        var request = new DangerDialogRequest($"Remove {remote.Name}", consequence, "Remove", CancelText) { Items = tracking.Value };

        if (!await dialogs.ConfirmDangerAsync(request))
        {
            return false;
        }

        var result = await runner.RunWriteAsync($"Remove {remote.Name}", false, cancellationToken => remotes.RemoveAsync(repo, remote.Name, cancellationToken));
        return Report(result.IsSuccess, $"Removed the remote {remote.Name}.");
    }

    private bool Report(bool succeeded, string message)
    {
        if (succeeded)
        {
            toasts.Success(message);
        }

        return succeeded;
    }
}
