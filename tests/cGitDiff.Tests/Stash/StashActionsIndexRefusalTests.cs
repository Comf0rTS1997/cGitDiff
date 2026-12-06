using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Stash;
using cGitDiff.Toasts;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Pickers;

public sealed class StashActionsIndexRefusalTests : IDisposable
{
    private const string IndexRefusedStderr = "error: patch failed: a.txt:1\nerror: a.txt: patch does not apply\nerror: conflicts in index. Try without --index.";

    private readonly PickerTestKit kit = new();
    private readonly RefusingStash stash = new();
    private readonly StashActions actions;
    private readonly StashEntry entry = PickerData.Stash(0, "WIP on main: fix the thing", "main");

    public StashActionsIndexRefusalTests()
    {
        kit.Focus("repo");
        actions = new StashActions(kit.Workspace, stash, kit.Runner, kit.Dialogs, kit.Safety, kit.Toasts, kit.RefCache, new ServiceCollection().BuildServiceProvider());
    }

    public void Dispose()
    {
        kit.Dispose();
    }

    [Fact]
    public async Task A_pop_git_refuses_to_stage_offers_the_plain_pop_and_runs_it_when_accepted()
    {
        await actions.PopAsync(entry);

        Assert.Equal("Apply without staging", Assert.Single(kit.Dialogs.Confirms).ConfirmText);
        Assert.Equal(["pop WithIndex", "pop WithoutIndex"], stash.Calls);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Success);
        Assert.Empty(kit.Dialogs.Errors);
    }

    [Fact]
    public async Task An_apply_git_refuses_to_stage_offers_the_plain_apply_and_runs_it_when_accepted()
    {
        await actions.ApplyAsync(entry);

        Assert.Single(kit.Dialogs.Confirms);
        Assert.Equal(["apply WithIndex", "apply WithoutIndex"], stash.Calls);
        Assert.Empty(kit.Dialogs.Errors);
    }

    [Fact]
    public async Task Declining_the_offer_applies_nothing_and_shows_no_error()
    {
        kit.Dialogs.ConfirmResult = false;

        await actions.PopAsync(entry);

        Assert.Equal(["pop WithIndex"], stash.Calls);
        Assert.Empty(kit.Dialogs.Errors);
        Assert.DoesNotContain(kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Success);
    }

    [Fact]
    public async Task Any_other_git_failure_goes_to_the_error_dialog_without_the_offer()
    {
        stash.Refusal = new GitError(["stash", "pop"], 1, "error: Your local changes would be overwritten.");

        await actions.PopAsync(entry);

        Assert.Empty(kit.Dialogs.Confirms);
        Assert.Single(kit.Dialogs.Errors);
        Assert.Equal(["pop WithIndex"], stash.Calls);
    }

    private sealed class RefusingStash : IStashService
    {
        public GitError Refusal { get; set; } = new(["stash", "pop"], 1, IndexRefusedStderr);

        public List<string> Calls { get; } = [];

        public Task<IReadOnlyList<StashEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<StashEntry>>([]);
        }

        public Task<bool> PushAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken)
        {
            return Task.FromResult(true);
        }

        public Task DropAsync(RepoContext repo, int index, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task BranchAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, int index, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<DiffFileChange>>([]);
        }

        public Task<MergeOperationOutcome> PopAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
        {
            return Run("pop", mode);
        }

        public Task<MergeOperationOutcome> ApplyAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
        {
            return Run("apply", mode);
        }

        private Task<MergeOperationOutcome> Run(string verb, StashRestoreMode mode)
        {
            Calls.Add($"{verb} {mode}");
            return mode == StashRestoreMode.WithIndex ? throw Refusal : Task.FromResult(MergeOperationOutcome.Completed);
        }
    }
}
