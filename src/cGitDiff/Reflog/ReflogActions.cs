using cGitDiff.Branch;
using cGitDiff.Core.Branch;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Shell;
using cGitDiff.Toasts;

namespace cGitDiff.Reflog;

/// <summary>What a row of the reflog window can do: check out, branch from, or reset the current branch to the commit of the row.</summary>
public sealed class ReflogActions
{
    private const string NewBranchTitle = "Create branch here";
    private const string NewBranchLabel = "Branch name";
    private const string NewBranchConfirm = "Create";
    private const string CancelText = "Cancel";
    private const string ProtectedResetAction = "move it to another commit";
    private const string HeadRevision = "HEAD";

    private readonly IBranchService branches;
    private readonly IMergeService merges;
    private readonly IRepoRefService refs;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly ISafetyGuard safety;
    private readonly IToastService toasts;

    public ReflogActions(
        IBranchService branches,
        IMergeService merges,
        IRepoRefService refs,
        IOperationRunner runner,
        IDialogService dialogs,
        ISafetyGuard safety,
        IToastService toasts)
    {
        this.branches = branches;
        this.merges = merges;
        this.refs = refs;
        this.runner = runner;
        this.dialogs = dialogs;
        this.safety = safety;
        this.toasts = toasts;
    }

    public async Task CheckoutAsync(RepoContext repo, GitObjectId commit)
    {
        var shortId = ShellFormat.ShortId(commit);
        var result = await runner.RunWriteAsync($"Check out {shortId}", true, token => branches.CheckoutDetachedAsync(repo, commit.ToString(), token));

        if (result.IsSuccess)
        {
            toasts.Success($"Checked out {shortId}; HEAD is detached.");
        }
    }

    public async Task CreateBranchAsync(RepoContext repo, GitObjectId commit)
    {
        var shortId = ShellFormat.ShortId(commit);
        var known = (await refs.GetRefsAsync(repo, CancellationToken.None)).Branches.Select(branch => branch.Name).ToList();
        var request = new PromptDialogRequest(NewBranchTitle, NewBranchLabel, $"restored-{shortId}", NewBranchConfirm, name => BranchNameRules.Validate(name, known));
        var name = await dialogs.PromptTextAsync(request);

        if (name is null)
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Create branch {name}", false, token => branches.CreateAsync(repo, name, commit.ToString(), BranchTrackMode.None, false, token));

        if (result.IsSuccess)
        {
            toasts.Success($"Created {name} at {shortId}.");
        }
    }

    public async Task ResetAsync(RepoContext repo, GitObjectId commit, MergeResetMode mode)
    {
        var current = (await refs.GetRefsAsync(repo, CancellationToken.None)).Head.BranchName ?? HeadRevision;

        if (!await safety.ConfirmProtectedBranchAsync(current, ProtectedResetAction) || !await ConfirmAsync(current, commit, mode))
        {
            return;
        }

        var shortId = ShellFormat.ShortId(commit);
        var result = await runner.RunWriteAsync($"Reset {current} to {shortId} ({mode.ToString().ToLowerInvariant()})", false, token => merges.ResetAsync(repo, commit.ToString(), mode, token));

        if (result.IsSuccess)
        {
            toasts.Success($"Reset {current} to {shortId}.");
        }
    }

    private Task<bool> ConfirmAsync(string current, GitObjectId commit, MergeResetMode mode)
    {
        if (mode != MergeResetMode.Hard)
        {
            return Task.FromResult(true);
        }

        var consequence = $"{current} moves to {ShellFormat.ShortId(commit)}, and every uncommitted change in the working tree and the index is discarded. Commits after it stay in the reflog.";
        return safety.ConfirmDestructiveAsync(SafetyAction.HardReset, new DangerDialogRequest($"Reset {current} hard?", consequence, "Reset hard", CancelText));
    }
}
