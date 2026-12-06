using cGitDiff.Core.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.RepoSettings;

/// <summary>Sets and removes the upstream of a branch from the palette; the settings window drives the same service from its drop-downs.</summary>
public sealed class RepoSettingsUpstreamActions
{
    private const string SetTitle = "Set the upstream of a branch";
    private const string UnsetTitle = "Remove the upstream of a branch";
    private const string BranchLabel = "Local branch";
    private const string UpstreamLabel = "Remote branch, for example origin/main";
    private const string NextText = "Next";
    private const string SetText = "Set upstream";
    private const string UnsetText = "Remove upstream";

    private readonly IWorkspace workspace;
    private readonly IRepoRefService refs;
    private readonly IBranchService branches;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;

    public RepoSettingsUpstreamActions(
        IWorkspace workspace,
        IRepoRefService refs,
        IBranchService branches,
        IOperationRunner runner,
        IDialogService dialogs,
        IToastService toasts)
    {
        this.workspace = workspace;
        this.refs = refs;
        this.branches = branches;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
    }

    public bool HasRepository => workspace.Repo is not null;

    /// <summary>Asks for a local branch and a remote branch, then makes the second the upstream of the first.</summary>
    public async Task SetPromptedAsync()
    {
        if (workspace.Repo is not { } repo || await ReadRefsAsync(repo) is not { } snapshot)
        {
            return;
        }

        if (snapshot.Branches.Count == 0 || snapshot.RemoteBranches.Count == 0)
        {
            toasts.Info("There is no local branch or no remote branch yet. Fetch first, then try again.");
            return;
        }

        var localNames = snapshot.Branches.Select(branch => branch.Name).ToHashSet(StringComparer.Ordinal);
        var remoteNames = snapshot.RemoteBranches.Select(remote => remote.Name).ToHashSet(StringComparer.Ordinal);
        var initial = snapshot.Head.BranchName ?? snapshot.Branches[0].Name;
        var name = await dialogs.PromptTextAsync(new PromptDialogRequest(SetTitle, BranchLabel, initial, NextText, text => ValidateMember(text, localNames, "a local branch")));

        if (name?.Trim() is not { } branch)
        {
            return;
        }

        var suggestion = SuggestUpstream(snapshot, branch);
        var upstream = await dialogs.PromptTextAsync(new PromptDialogRequest($"Upstream of {branch}", UpstreamLabel, suggestion, SetText, text => ValidateMember(text, remoteNames, "a remote branch")));

        if (upstream?.Trim() is { } chosen)
        {
            await SetAsync(repo, branch, chosen);
        }
    }

    /// <summary>Asks for a branch that has an upstream and removes that setting.</summary>
    public async Task UnsetPromptedAsync()
    {
        if (workspace.Repo is not { } repo || await ReadRefsAsync(repo) is not { } snapshot)
        {
            return;
        }

        var tracking = snapshot.Branches.Where(branch => branch.HasUpstream).Select(branch => branch.Name).ToList();

        if (tracking.Count == 0)
        {
            toasts.Info("No local branch has an upstream.");
            return;
        }

        var allowed = tracking.ToHashSet(StringComparer.Ordinal);
        var initial = snapshot.Head.BranchName is { } current && allowed.Contains(current) ? current : tracking[0];
        var name = await dialogs.PromptTextAsync(new PromptDialogRequest(UnsetTitle, BranchLabel, initial, UnsetText, text => ValidateMember(text, allowed, "a branch with an upstream")));

        if (name?.Trim() is { } branch)
        {
            await UnsetAsync(repo, branch);
        }
    }

    private static string? ValidateMember(string text, IReadOnlySet<string> allowed, string what)
    {
        var trimmed = text.Trim();
        return allowed.Contains(trimmed) ? null : trimmed.Length == 0 ? $"Enter {what}." : $"'{trimmed}' is not {what}.";
    }

    private static string SuggestUpstream(RepoRefs snapshot, string branch)
    {
        var existing = snapshot.Branches.FirstOrDefault(local => local.Name == branch)?.Upstream;
        return existing ?? snapshot.RemoteBranches.FirstOrDefault(remote => remote.BranchName == branch)?.Name ?? string.Empty;
    }

    private async Task<RepoRefs?> ReadRefsAsync(RepoContext repo)
    {
        var read = await runner.RunReadAsync("Read the branches", cancellationToken => refs.GetRefsAsync(repo, cancellationToken));
        return read.IsSuccess ? read.Value : null;
    }

    private async Task SetAsync(RepoContext repo, string branch, string upstream)
    {
        var result = await runner.RunWriteAsync($"Track {upstream} from {branch}", false, cancellationToken => branches.SetUpstreamAsync(repo, branch, upstream, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success($"{branch} now tracks {upstream}.");
        }
    }

    private async Task UnsetAsync(RepoContext repo, string branch)
    {
        var result = await runner.RunWriteAsync($"Remove the upstream of {branch}", false, cancellationToken => branches.UnsetUpstreamAsync(repo, branch, cancellationToken));

        if (result.IsSuccess)
        {
            toasts.Success($"{branch} has no upstream now.");
        }
    }
}
