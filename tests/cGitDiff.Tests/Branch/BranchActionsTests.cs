using cGitDiff.Branch;
using cGitDiff.Core.Branch;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Pickers;

public sealed class BranchActionsTests : IDisposable
{
    private readonly PickerTestKit kit = new();

    public BranchActionsTests()
    {
        kit.Refs.Refs = PickerData.Refs(
            [
                PickerData.Local("main", "origin/main", 0, 0, null),
                PickerData.Local("feature/x"),
                PickerData.Local("feature/pushed", "origin/feature/pushed", 1, 0, null),
            ],
            [PickerData.Remote("origin/main"), PickerData.Remote("origin/feature/pushed")],
            "main");
        kit.Focus("repo");
        TestAsync.Run(kit.RefCache.RefreshAsync(kit.Workspace.Repo!, CancellationToken.None));
    }

    public void Dispose()
    {
        kit.Dispose();
    }

    private static GitError Failure(string stderr)
    {
        return new GitError(["git"], 1, stderr);
    }

    [Fact]
    public async Task Delete_OfAMergedBranch_AsksOnce_AndDeletesWithoutForce()
    {
        await kit.BranchActions.DeleteAsync("feature/x");

        Assert.Single(kit.Dialogs.Dangers);
        Assert.Equal(["delete feature/x force=False"], kit.Branches.Calls);
    }

    [Fact]
    public async Task Delete_WhenTheConfirmationIsDeclined_DeletesNothing()
    {
        kit.Dialogs.DangerResult = false;

        await kit.BranchActions.DeleteAsync("feature/x");

        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task Delete_WithTheConfirmToggleOff_DoesNotAskButStillDeletes()
    {
        kit.Settings.Store.Update<SafetySettings>(settings => settings with { ConfirmDeleteBranch = false });

        await kit.BranchActions.DeleteAsync("feature/x");

        Assert.Empty(kit.Dialogs.Dangers);
        Assert.Equal(["delete feature/x force=False"], kit.Branches.Calls);
    }

    [Fact]
    public async Task Delete_WhenGitRefusesBecauseItIsUnmerged_OffersTheForcedDeleteAsADangerStep()
    {
        kit.Branches.SoftDeleteFailure = Failure("error: the branch 'feature/x' is not fully merged.");

        await kit.BranchActions.DeleteAsync("feature/x");

        Assert.Equal(2, kit.Dialogs.Dangers.Count);
        Assert.Equal("Delete anyway (-D)", kit.Dialogs.Dangers[1].ConfirmText);
        Assert.Equal(["delete feature/x force=False", "delete feature/x force=True"], kit.Branches.Calls);
        Assert.Empty(kit.Dialogs.Errors);
    }

    [Fact]
    public async Task Delete_WhenTheForcedDeleteIsDeclined_KeepsTheBranch()
    {
        kit.Branches.SoftDeleteFailure = Failure("error: the branch 'feature/x' is not fully merged.");
        kit.Dialogs.DangerAnswers.Enqueue(true);
        kit.Dialogs.DangerAnswers.Enqueue(false);

        await kit.BranchActions.DeleteAsync("feature/x");

        Assert.Equal(["delete feature/x force=False"], kit.Branches.Calls);
    }

    [Fact]
    public async Task Delete_WhenGitFailsForAnotherReason_ShowsTheError_AndOffersNoForce()
    {
        kit.Branches.SoftDeleteFailure = Failure("error: Cannot delete branch 'feature/x' checked out at somewhere");

        await kit.BranchActions.DeleteAsync("feature/x");

        Assert.Single(kit.Dialogs.Errors);
        Assert.Single(kit.Dialogs.Dangers);
    }

    [Fact]
    public async Task DeleteOnTheServer_AsksWithADangerDialog_EvenWithTheLocalBranchToggleOff()
    {
        kit.Settings.Store.Update<SafetySettings>(settings => settings with { ConfirmDeleteBranch = false });

        await kit.BranchActions.DeleteRemoteAsync("origin/feature/pushed");

        Assert.Single(kit.Dialogs.Dangers);
        Assert.Equal(["deleteRemote origin feature/pushed"], kit.Branches.Calls);
    }

    [Fact]
    public async Task DeleteOnTheServer_SkipsTheDialog_WhenItsOwnToggleIsOff()
    {
        kit.Settings.Store.Update<SafetySettings>(settings => settings with { ConfirmDeleteRemoteRef = false });

        await kit.BranchActions.DeleteRemoteAsync("origin/feature/pushed");

        Assert.Empty(kit.Dialogs.Dangers);
        Assert.Equal(["deleteRemote origin feature/pushed"], kit.Branches.Calls);
    }

    [Fact]
    public async Task Push_OfABranchWithoutAnUpstream_AsksToPublish_ThenSetsTheUpstream()
    {
        await kit.BranchActions.PushAsync("feature/x");

        Assert.Single(kit.Dialogs.Confirms);
        var push = Assert.Single(kit.Sync.Pushes);
        Assert.Equal(("origin", "feature/x", true, false), (push.Remote, push.Branch, push.SetUpstream, push.ForceWithLease));
    }

    [Fact]
    public async Task Push_OfATrackedBranch_PushesToItsRemote_WithoutAsking()
    {
        await kit.BranchActions.PushAsync("feature/pushed");

        Assert.Empty(kit.Dialogs.Confirms);
        var push = Assert.Single(kit.Sync.Pushes);
        Assert.Equal(("origin", "feature/pushed", false), (push.Remote, push.Branch, push.SetUpstream));
        Assert.Null(push.Destination);
    }

    [Fact]
    public async Task Push_OfABranchTrackingAnotherName_PushesToTheBranchItTracks()
    {
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("fix", "origin/main", 1, 0, null)], [PickerData.Remote("origin/main")], "fix");
        await kit.RefCache.RefreshAsync(kit.Workspace.Repo!, CancellationToken.None);

        await kit.BranchActions.PushAsync("fix");

        var push = Assert.Single(kit.Sync.Pushes);
        Assert.Equal(("origin", "fix", "main"), (push.Remote, push.Branch, push.Destination));
    }

    [Fact]
    public async Task Push_WhenTheServerRejectsIt_AsksBeforeAnyForce_AndOnlyEverForcesWithLease()
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [rejected] feature/pushed -> feature/pushed (non-fast-forward)"));

        await kit.BranchActions.PushAsync("feature/pushed");

        Assert.Single(kit.Dialogs.Dangers);
        Assert.Equal([false, true], kit.Sync.Pushes.Select(push => push.ForceWithLease));
        Assert.Empty(kit.Dialogs.Errors);
    }

    [Theory]
    [InlineData("! [rejected] feature/pushed -> feature/pushed (stale info)")]
    [InlineData("! [rejected] feature/pushed -> feature/pushed (non-fast-forward)")]
    public async Task Push_WhenTheLeaseRefusesTheForce_SaysNothingWasOverwritten_InsteadOfAGitErrorLine(string refusal)
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [rejected] feature/pushed -> feature/pushed (non-fast-forward)"));
        kit.Sync.PushFailures.Enqueue(Failure(refusal));

        await kit.BranchActions.PushAsync("feature/pushed");

        var error = Assert.Single(kit.Dialogs.Errors);
        Assert.Equal("Force push refused", error.Title);
        Assert.Contains("Nothing was overwritten", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(kit.Toasts.Toasts, toast => toast.Text.Contains("Force pushed", StringComparison.Ordinal));
        Assert.Equal(2, kit.Sync.Pushes.Count);
    }

    [Fact]
    public async Task Push_WhenTheForceFailsForAnotherReason_ShowsGitsOwnError()
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [rejected] feature/pushed -> feature/pushed (non-fast-forward)"));
        kit.Sync.PushFailures.Enqueue(Failure("fatal: unable to access 'https://example/': Could not resolve host"));

        await kit.BranchActions.PushAsync("feature/pushed");

        var error = Assert.Single(kit.Dialogs.Errors);
        Assert.NotEqual("Force push refused", error.Title);
    }

    [Fact]
    public async Task Push_TheForceQuestion_PromisesOnlyWhatTheLeaseDoes()
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [rejected] feature/pushed -> feature/pushed (non-fast-forward)"));

        await kit.BranchActions.PushAsync("feature/pushed");

        var consequence = Assert.Single(kit.Dialogs.Dangers).Consequence;
        Assert.Contains("refuses while the remote has commits you have not integrated", consequence, StringComparison.Ordinal);
        Assert.DoesNotContain("since your last fetch", consequence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Push_WhenTheForceIsDeclined_PushesNothingMore()
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [rejected] (non-fast-forward)"));
        kit.Dialogs.DangerResult = false;

        await kit.BranchActions.PushAsync("feature/pushed");

        Assert.Single(kit.Sync.Pushes);
    }

    [Fact]
    public async Task Push_ForcingAProtectedBranch_AsksTheProtectedQuestionToo()
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [rejected] main -> main (non-fast-forward)"));

        await kit.BranchActions.PushAsync("main");

        Assert.Contains(kit.Dialogs.Confirms, request => request.Message.Contains("protected", StringComparison.Ordinal));
        Assert.Equal(2, kit.Sync.Pushes.Count);
    }

    [Fact]
    public async Task Push_WhenGitFailsForAnotherReason_ShowsTheError_AndDoesNotOfferAForce()
    {
        kit.Sync.PushFailures.Enqueue(Failure("fatal: unable to access 'https://example/': Could not resolve host"));

        await kit.BranchActions.PushAsync("feature/pushed");

        Assert.Single(kit.Dialogs.Errors);
        Assert.Empty(kit.Dialogs.Dangers);
        Assert.Single(kit.Sync.Pushes);
    }

    [Fact]
    public async Task Push_WhenAHookDeclinesIt_ShowsTheError_AndDoesNotOfferAForce()
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [remote rejected] feature/pushed -> feature/pushed (pre-receive hook declined)"));

        await kit.BranchActions.PushAsync("feature/pushed");

        Assert.Single(kit.Dialogs.Errors);
        Assert.Empty(kit.Dialogs.Dangers);
        Assert.Single(kit.Sync.Pushes);
    }

    [Fact]
    public async Task Push_WhenTheLeaseIsStale_OffersTheForceAgain()
    {
        kit.Sync.PushFailures.Enqueue(Failure("! [rejected] feature/pushed -> feature/pushed (stale info)"));

        await kit.BranchActions.PushAsync("feature/pushed");

        Assert.Single(kit.Dialogs.Dangers);
        Assert.Equal([false, true], kit.Sync.Pushes.Select(push => push.ForceWithLease));
    }

    [Fact]
    public async Task NewBranch_FromTheDialog_CreatesWithoutTracking_AndSwitchesToIt()
    {
        kit.Dialogs.FillCustom = content => ((BranchCreateDialogViewModel)content).Name = "feature/new";

        await kit.BranchActions.NewBranchAsync(null);

        Assert.Equal(["create feature/new HEAD None checkout=True"], kit.Branches.Calls);
    }

    [Fact]
    public async Task NewBranch_ShowsTheHeadCommitReadOnly_WithItsSubjectAndAHeadMark()
    {
        kit.HistoryLog.Subjects["HEAD"] = "Fix the crash on open";
        BranchCreateDialogViewModel? dialog = null;
        kit.Dialogs.FillCustom = content => dialog = (BranchCreateDialogViewModel)content;
        kit.Dialogs.CustomResult = false;

        await kit.BranchActions.NewBranchAsync(null);

        Assert.Equal("Fix the crash on open", dialog!.StartSummary!.Message);
        Assert.True(dialog.StartSummary.IsHead);
        Assert.Equal("(HEAD)", dialog.StartSummary.HeadMark);
        Assert.True(dialog.ShowStartSummary);
        Assert.False(dialog.ShowStartEditor);
    }

    [Fact]
    public async Task NewBranch_FromACommit_ShowsThatCommit_AndChangeBringsTheEditableBoxBack()
    {
        kit.HistoryLog.Subjects["abc1234"] = "A commit";
        BranchCreateDialogViewModel? dialog = null;
        kit.Dialogs.FillCustom = content =>
        {
            dialog = (BranchCreateDialogViewModel)content;
            Assert.False(dialog.StartSummary!.IsHead);
            Assert.True(dialog.ShowStartSummary);
            dialog.EditStartCommand.Execute(null);
            Assert.False(dialog.ShowStartSummary);
            Assert.True(dialog.ShowStartEditor);
            dialog.Name = "mine";
            dialog.StartPoint = "other-branch";
        };

        await kit.BranchActions.NewBranchAsync("abc1234");

        Assert.Equal(["create mine other-branch None checkout=True"], kit.Branches.Calls);
    }

    [Fact]
    public async Task NewBranch_FromAStartPointThatDoesNotResolve_KeepsTheEditableBox()
    {
        BranchCreateDialogViewModel? dialog = null;
        kit.Dialogs.FillCustom = content => dialog = (BranchCreateDialogViewModel)content;
        kit.Dialogs.CustomResult = false;

        await kit.BranchActions.NewBranchAsync("no-such-thing");

        Assert.Null(dialog!.StartSummary);
        Assert.True(dialog.ShowStartEditor);
        Assert.False(dialog.ShowStartSummary);
    }

    [Fact]
    public async Task NewBranch_FromARemoteStartPoint_TracksOnlyWhenTheUserTicksIt()
    {
        kit.Dialogs.FillCustom = content =>
        {
            var dialog = (BranchCreateDialogViewModel)content;
            dialog.Name = "mine";
            dialog.Track = true;
        };

        await kit.BranchActions.NewBranchAsync("origin/main");

        Assert.Equal(["create mine origin/main Track checkout=True"], kit.Branches.Calls);
    }

    [Fact]
    public async Task NewBranch_WhenTheDialogIsCancelled_CreatesNothing()
    {
        kit.Dialogs.CustomResult = false;

        await kit.BranchActions.NewBranchAsync(null);

        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task Rename_ValidatesTheNewName_AndRenames()
    {
        kit.Dialogs.PromptAnswer = "feature/renamed";

        await kit.BranchActions.RenameAsync("feature/x");

        Assert.Equal(["rename feature/x feature/renamed"], kit.Branches.Calls);
        var validate = kit.Dialogs.LastPromptValidate!;
        Assert.Equal("Enter a different name.", validate("feature/x"));
        Assert.Contains("already exists", validate("main"), StringComparison.Ordinal);
        Assert.Null(validate("fine-name"));
    }

    [Fact]
    public async Task Merge_UsesThePreselectedBranch_AndTheChosenStrategy()
    {
        kit.Dialogs.FillCustom = content => ((BranchIntegrateDialogViewModel)content).IsNoFastForward = true;

        await kit.BranchActions.MergeIntoCurrentAsync("feature/x");

        Assert.Equal(["merge feature/x NoFf"], kit.Merges.Calls);
        Assert.Contains(kit.Toasts.ActionToasts, toast => toast.Kind == ToastKind.Success);
    }

    [Fact]
    public async Task AMergeThatWorked_OffersUndo_AndClickingItUndoesTheLastOperation()
    {
        await kit.BranchActions.MergeIntoCurrentAsync("feature/x");

        var toast = Assert.Single(kit.Toasts.ActionToasts);
        Assert.Empty(kit.Toasts.Toasts);
        Assert.Equal("Merged feature/x.", toast.Text);
        Assert.Equal("Undo", toast.Action.Label);
        toast.Action.Invoke();
        Assert.Equal(1, kit.Undo.Calls);
    }

    [Fact]
    public async Task ARebaseThatWorked_OffersUndoToo()
    {
        await kit.BranchActions.RebaseCurrentOntoAsync("origin/feature/pushed");

        var toast = Assert.Single(kit.Toasts.ActionToasts);
        Assert.Equal("Rebased onto origin/feature/pushed.", toast.Text);
        toast.Action.Invoke();
        Assert.Equal(1, kit.Undo.Calls);
    }

    [Fact]
    public async Task AMergeThatStopsOrChangesNothing_OffersNoUndo()
    {
        kit.Merges.Outcome = MergeOperationOutcome.Stopped;
        await kit.BranchActions.MergeIntoCurrentAsync("feature/x");
        kit.Merges.Outcome = MergeOperationOutcome.NothingToDo;
        await kit.BranchActions.MergeIntoCurrentAsync("feature/x");

        Assert.Empty(kit.Toasts.ActionToasts);
    }

    [Fact]
    public async Task Merge_IntoAProtectedBranch_AsksFirst_AndDoesNothingWhenDeclined()
    {
        kit.Dialogs.ConfirmResult = false;

        await kit.BranchActions.MergeIntoCurrentAsync("feature/x");

        Assert.Single(kit.Dialogs.Confirms);
        Assert.Empty(kit.Merges.Calls);
    }

    [Fact]
    public async Task Merge_ThatStopsOnConflicts_SaysSo()
    {
        kit.Merges.Outcome = MergeOperationOutcome.Stopped;

        await kit.BranchActions.MergeIntoCurrentAsync("feature/x");

        Assert.Contains(kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning);
    }

    [Fact]
    public async Task Merge_WithSquash_TellsTheUserToWriteTheMessage()
    {
        kit.Dialogs.FillCustom = content => ((BranchIntegrateDialogViewModel)content).IsSquash = true;

        await kit.BranchActions.MergeIntoCurrentAsync("feature/x");

        Assert.Equal(["merge feature/x Squash"], kit.Merges.Calls);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("commit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rebase_OffersEveryOtherBranchAndRemote_PreselectsTheClickedOne_AndRebases()
    {
        IReadOnlyList<string>? targets = null;
        string? chosen = null;
        kit.Dialogs.FillCustom = content =>
        {
            var dialog = (BranchIntegrateDialogViewModel)content;
            targets = dialog.Targets;
            chosen = dialog.SelectedTarget;
        };

        await kit.BranchActions.RebaseCurrentOntoAsync("origin/feature/pushed");

        Assert.Equal("origin/feature/pushed", chosen);
        Assert.DoesNotContain("main", targets!);
        Assert.Contains("feature/x", targets!);
        Assert.Contains("origin/main", targets!);
        Assert.Equal(["rebase origin/feature/pushed"], kit.Merges.Calls);
    }

    [Fact]
    public async Task ShowInHistory_NavigatesToTheHistoryPage_WithTheRefName()
    {
        await kit.BranchActions.ShowInHistoryAsync("feature/x");

        var (key, parameter) = Assert.Single(kit.Navigator.Navigations);
        Assert.Equal(cGitDiff.Workspace.WorkspacePageKeys.History, key);
        Assert.Equal("feature/x", ((cGitDiff.History.HistoryPageRequest)parameter!).RefName);
    }

    [Fact]
    public async Task WithoutARepository_NoActionDoesAnything()
    {
        kit.Workspace.Close();

        await kit.BranchActions.CheckoutAsync("main");
        await kit.BranchActions.DeleteAsync("main");
        await kit.BranchActions.PushAsync("main");

        Assert.Empty(kit.Branches.Calls);
        Assert.Empty(kit.Sync.Pushes);
        Assert.False(kit.BranchActions.HasRepository);
    }

    [Fact]
    public async Task Checkout_ThroughTheRunner_ReportsFailureWithGitsOwnWords()
    {
        kit.Branches.SoftDeleteFailure = null;
        var failing = new FailingBranches(Failure("error: pathspec 'x' did not match"));
        var actions = new BranchActions(kit.Workspace, failing, kit.Merges, kit.Sync, kit.Runner, kit.Dialogs, kit.Safety, kit.Toasts, kit.Navigator, kit.Windows, kit.RefCache, kit.HistoryLog, new cGitDiff.Tests.Shell.FakeOperationUndo());

        await actions.CheckoutAsync("x");

        var error = Assert.Single(kit.Dialogs.Errors);
        Assert.Contains("pathspec", error.Message, StringComparison.Ordinal);
    }

    private sealed class FailingBranches : IBranchService
    {
        private readonly GitError error;

        public FailingBranches(GitError error)
        {
            this.error = error;
        }

        public Task CreateAsync(RepoContext repo, string name, string startPoint, BranchTrackMode trackMode, bool checkout, CancellationToken cancellationToken) => Task.FromException(error);

        public Task CheckoutAsync(RepoContext repo, string name, CancellationToken cancellationToken) => Task.FromException(error);

        public Task CheckoutDetachedAsync(RepoContext repo, string rev, CancellationToken cancellationToken) => Task.FromException(error);

        public Task CheckoutAndTrackAsync(RepoContext repo, string remoteBranch, string localName, CancellationToken cancellationToken) => Task.FromException(error);

        public Task RenameAsync(RepoContext repo, string oldName, string newName, CancellationToken cancellationToken) => Task.FromException(error);

        public Task DeleteAsync(RepoContext repo, string name, bool force, CancellationToken cancellationToken) => Task.FromException(error);

        public Task DeleteRemoteAsync(RepoContext repo, string remote, string branch, CancellationToken cancellationToken) => Task.FromException(error);

        public Task SetUpstreamAsync(RepoContext repo, string branch, string upstream, CancellationToken cancellationToken) => Task.FromException(error);

        public Task UnsetUpstreamAsync(RepoContext repo, string branch, CancellationToken cancellationToken) => Task.FromException(error);

        public Task<bool> IsMergedAsync(RepoContext repo, string branch, string into, CancellationToken cancellationToken) => Task.FromException<bool>(error);
    }
}
