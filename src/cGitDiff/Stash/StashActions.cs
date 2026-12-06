using cGitDiff.Branch;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Diff;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Stash;

/// <summary>Every stash action a user can start from the picker or the palette; one per window.</summary>
public sealed class StashActions
{
    private const string CancelText = "Cancel";
    private const string BaseSuffix = "^1";
    private const string DetachedBranchText = "detached HEAD";
    private const int ShortIdLength = 7;
    private const string IndexRefusedTitle = "The staged changes cannot be put back";
    private const string IndexRefusedMessage = "Git could not restore what was staged in this stash, because the index already has changes that clash with it. Apply the stash without its staged state instead? Everything it holds comes back as unstaged changes.";
    private const string IndexRefusedConfirm = "Apply without staging";
    private const string PopLabel = "Pop";
    private const string ApplyLabel = "Apply";
    private const string CloseText = "Close";
    private const string StashGoneText = "That stash is no longer in the stash list, so it cannot be popped.";

    private readonly IWorkspace workspace;
    private readonly IStashService stashes;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly ISafetyGuard safety;
    private readonly IToastService toasts;
    private readonly PickerRefCache refCache;
    private readonly IServiceProvider services;
    private readonly StashToss toss;

    /// <summary>For callers without a window, such as tests: the stash plays no animation because nothing listens to its toss.</summary>
    internal StashActions(
        IWorkspace workspace,
        IStashService stashes,
        IOperationRunner runner,
        IDialogService dialogs,
        ISafetyGuard safety,
        IToastService toasts,
        PickerRefCache refCache,
        IServiceProvider services)
        : this(workspace, stashes, runner, dialogs, safety, toasts, refCache, services, new StashToss())
    {
    }

    public StashActions(
        IWorkspace workspace,
        IStashService stashes,
        IOperationRunner runner,
        IDialogService dialogs,
        ISafetyGuard safety,
        IToastService toasts,
        PickerRefCache refCache,
        IServiceProvider services,
        StashToss toss)
    {
        this.workspace = workspace;
        this.stashes = stashes;
        this.runner = runner;
        this.dialogs = dialogs;
        this.safety = safety;
        this.toasts = toasts;
        this.refCache = refCache;
        this.services = services;
        this.toss = toss;
    }

    public bool HasRepository => workspace.Repo is not null;

    /// <summary>Applies the stash and drops it; when it conflicts git keeps it, and the toast says so.</summary>
    public async Task PopAsync(StashEntry entry)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var outcome = await RunStashAsync($"Pop stash@{{{entry.Index}}}", token => RestoreAsync(repo, entry, true, token));
        switch (outcome)
        {
            case MergeOperationOutcome.Completed:
                toasts.Success("Stash popped.");
                break;
            case MergeOperationOutcome.Stopped:
                toasts.Warning("The stash hit conflicts. Git kept the stash; resolve the conflicts, then drop it.");
                break;
            case MergeOperationOutcome.NothingToDo:
                toasts.Info("The stash had nothing to apply.");
                break;
        }
    }

    public async Task ApplyAsync(StashEntry entry)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var outcome = await RunStashAsync($"Apply stash@{{{entry.Index}}}", token => RestoreAsync(repo, entry, false, token));
        switch (outcome)
        {
            case MergeOperationOutcome.Completed:
                toasts.Success("Stash applied.");
                break;
            case MergeOperationOutcome.Stopped:
                toasts.Warning("The stash hit conflicts. Resolve them in the Changes page.");
                break;
        }
    }

    public async Task DropAsync(StashEntry entry)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var consequence = $"stash@{{{entry.Index}}} ({entry.Message}) is deleted. Its changes can only be recovered from the reflog.";
        if (!await safety.ConfirmDestructiveAsync(SafetyAction.DropStash, new DangerDialogRequest($"Drop stash@{{{entry.Index}}}?", consequence, "Drop", CancelText)))
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Drop stash@{{{entry.Index}}}", false, token => stashes.DropAsync(repo, entry.Id, token));
        if (result.IsSuccess)
        {
            toasts.Success("Stash dropped.");
        }
    }

    public async Task BranchAsync(StashEntry entry)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var existing = refCache.Latest?.Branches.Select(branch => branch.Name).ToList() ?? [];
        var prompt = new PromptDialogRequest("Branch from stash", "Branch name", string.Empty, "Create and pop", text => BranchNameRules.Validate(text, existing));
        var name = await dialogs.PromptTextAsync(prompt);
        if (name is null)
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Branch {name} from stash", false, token => stashes.BranchAsync(repo, entry.Id, name, token));
        if (result.IsSuccess)
        {
            toasts.Success($"Switched to {name} with the stash applied.");
        }
    }

    /// <summary>Opens the dialog that lists the files of the stash and shows their diffs, and pops the stash when confirmed.</summary>
    public async Task ShowChangesAsync(StashEntry entry)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var log = services.GetRequiredService<IHistoryLogService>();
        var read = await runner.RunReadAsync("Read stash", async token => (Files: await stashes.GetFilesAsync(repo, entry.Id, token), Base: await log.GetHeaderAsync(repo, entry.Id + BaseSuffix, token)));
        if (!read.IsSuccess)
        {
            return;
        }

        using var dialog = new StashChangesDialogViewModel(repo, entry.Id, read.Value.Files, services.GetRequiredService<DiffViewModel>(), toasts)
        {
            Header = DescribeStash(entry, read.Value.Base),
        };
        var title = $"stash@{{{entry.Index}}} \u00b7 {entry.Message}";
        var request = new CustomDialogRequest(title, dialog, PopLabel, CloseText)
        {
            SecondaryText = ApplyLabel,
            SecondaryConfirms = true,
            SecondaryAction = dialog.ChooseApply,
        };
        if (!await dialogs.ShowCustomAsync(request))
        {
            return;
        }

        await (dialog.Choice == StashDialogChoice.Apply ? ApplyAsync(entry) : PopAsync(entry));
    }

    private static string DescribeStash(StashEntry entry, HistoryCommitHeader? baseCommit)
    {
        var branch = entry.Branch ?? DetachedBranchText;
        var basedOn = baseCommit is null ? string.Empty : $" \u00b7 based on {baseCommit.Id.ToShortString(ShortIdLength)} {baseCommit.Subject}";
        return $"On {branch}{basedOn} \u00b7 {entry.Time.LocalDateTime:g}";
    }

    /// <summary>Asks for a message and whether to include untracked files, then stashes the working changes.</summary>
    public async Task StashChangesAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var dialog = new StashCreateDialogViewModel();
        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest("Stash changes", dialog, "Stash", CancelText)))
        {
            return;
        }

        await StashAsync("Stash changes", dialog.ToRequest());
    }

    /// <summary>Stashes through the operation runner and, when something was stashed, shows "Changes stashed." with a Pop button; the one path of the palette and the Changes panel.</summary>
    public async Task StashAsync(string label, StashPushRequest request)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var flight = toss.Begin(StashTossRequest.Of(request));

        // The push settles the flight itself, since the runner returns only after an error dialog is closed; this is the backstop for a work item that never ran.
        try
        {
            var result = await runner.RunAsync(new OperationRequest<(bool Pushed, StashEntry? Created)>(label, (_, token) => PushAsync(repo, request, flight, token), RepoChangeFlags.All));
            if (!result.IsSuccess)
            {
                return;
            }

            if (!result.Value.Pushed)
            {
                toasts.Info("Nothing to stash.");
                return;
            }

            OfferPop(result.Value.Created);
        }
        finally
        {
            flight.Fail();
        }
    }

    /// <summary>Pops the stash a toast offered, after checking that it is still in the stash list.</summary>
    public async Task PopCreatedAsync(StashEntry created)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var list = await runner.RunReadAsync("Read stashes", token => stashes.ListAsync(repo, token));
        if (!list.IsSuccess)
        {
            return;
        }

        if (list.Value!.FirstOrDefault(entry => entry.Id == created.Id) is not { } current)
        {
            toasts.Info(StashGoneText);
            return;
        }

        await PopAsync(current);
    }

    private async Task<(bool Pushed, StashEntry? Created)> PushAsync(RepoContext repo, StashPushRequest request, StashTossFlight flight, CancellationToken token)
    {
        try
        {
            if (!await stashes.PushAsync(repo, request, token))
            {
                return (false, null);
            }

            flight.Succeed();
        }
        finally
        {
            flight.Fail();
        }

        var list = await stashes.ListAsync(repo, token);
        return (true, list.FirstOrDefault());
    }

    private void OfferPop(StashEntry? created)
    {
        if (created is null)
        {
            toasts.Success("Changes stashed.");
            return;
        }

        toasts.Show(ToastKind.Success, "Changes stashed.", new ToastAction(PopLabel, () => _ = PickerBackgroundWork.RunAsync(() => PopCreatedAsync(created), toasts)));
    }

    private async Task<MergeOperationOutcome?> RunStashAsync(string label, Func<CancellationToken, Task<MergeOperationOutcome?>> work)
    {
        var result = await runner.RunAsync(new OperationRequest<MergeOperationOutcome?>(label, (_, token) => work(token), RepoChangeFlags.All));
        return result.IsSuccess ? result.Value : null;
    }

    /// <summary>Puts the stash back with its staged state; when git refuses that, asks before applying without it and returns null if the user declines.</summary>
    private async Task<MergeOperationOutcome?> RestoreAsync(RepoContext repo, StashEntry entry, bool pop, CancellationToken token)
    {
        try
        {
            return await RunRestoreAsync(repo, entry, pop, StashRestoreMode.WithIndex, token);
        }
        catch (GitError error) when (StashApplyFailure.IsIndexRefused(error))
        {
            var request = new ConfirmDialogRequest(IndexRefusedTitle, IndexRefusedMessage, IndexRefusedConfirm, CancelText);

            if (!await dialogs.ConfirmAsync(request))
            {
                return null;
            }

            return await RunRestoreAsync(repo, entry, pop, StashRestoreMode.WithoutIndex, token);
        }
    }

    private Task<MergeOperationOutcome> RunRestoreAsync(RepoContext repo, StashEntry entry, bool pop, StashRestoreMode mode, CancellationToken token)
    {
        return pop ? stashes.PopAsync(repo, entry.Id, mode, token) : stashes.ApplyAsync(repo, entry.Id, mode, token);
    }
}
