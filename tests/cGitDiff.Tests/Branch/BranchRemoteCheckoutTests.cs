using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Picker;

namespace cGitDiff.Tests.Pickers;

/// <summary>Checkout and track on a remote branch must never silently switch to a local branch that follows something else.</summary>
public sealed class BranchRemoteCheckoutTests : IDisposable
{
    private readonly PickerTestKit kit = new();

    public BranchRemoteCheckoutTests()
    {
        Use(
            [
                PickerData.Local("main", "origin/main", 0, 0, null),
                PickerData.Local("docs"),
                PickerData.Local("topic", "origin/topic", 0, 0, null),
            ]);
    }

    public void Dispose()
    {
        kit.Dispose();
    }

    private void Use(IReadOnlyList<LocalBranchInfo> branches)
    {
        kit.Refs.Refs = PickerData.Refs(
            branches,
            [PickerData.Remote("origin/main"), PickerData.Remote("upstream/main"), PickerData.Remote("upstream/docs"), PickerData.Remote("origin/topic")],
            "topic");
        var repo = kit.Workspace.Repo ?? kit.Focus("repo");
        TestAsync.Run(kit.RefCache.RefreshAsync(repo, CancellationToken.None));
    }

    [Fact]
    public async Task ASameNamedLocalBranchThatTracksAnotherRemote_IsNotSilentlyCheckedOut()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(null);

        await kit.BranchActions.CheckoutRemoteAsync("upstream/main");

        var choice = Assert.Single(kit.Dialogs.Choices);
        Assert.Contains("origin/main", choice.Message, StringComparison.Ordinal);
        Assert.Contains("upstream/main", choice.Message, StringComparison.Ordinal);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task ASameNamedLocalBranchWithNoUpstream_AsksToo()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(null);

        await kit.BranchActions.CheckoutRemoteAsync("upstream/docs");

        Assert.Single(kit.Dialogs.Choices);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task ChoosingAnotherName_CreatesTheTrackingBranchUnderThatName()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(0);
        kit.Dialogs.PromptAnswer = "upstream-main";

        await kit.BranchActions.CheckoutRemoteAsync("upstream/main");

        Assert.Equal([new SyncFetchRequest("upstream", false) { Branch = "main" }], kit.Sync.Fetches);
        Assert.Equal(["track upstream/main as upstream-main"], kit.Branches.Calls);
        var validate = kit.Dialogs.LastPromptValidate!;
        Assert.Contains("already exists", validate("main"), StringComparison.Ordinal);
        Assert.Null(validate("upstream-main"));
    }

    [Fact]
    public async Task ChoosingAnotherName_ThenCancellingTheNamePrompt_ChangesNothing()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(0);
        kit.Dialogs.PromptAnswer = null;

        await kit.BranchActions.CheckoutRemoteAsync("upstream/main");

        Assert.Empty(kit.Sync.Fetches);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task ChoosingToRetrack_PointsTheLocalBranchAtTheRemoteOne_ThenChecksItOut()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(1);

        await kit.BranchActions.CheckoutRemoteAsync("upstream/main");

        Assert.Equal(["upstream main upstream/main", "checkout main"], kit.Branches.Calls);
        Assert.Empty(kit.Sync.Fetches);
    }

    [Fact]
    public async Task ALocalBranchThatTracksTheRemoteBranchUnderAnotherName_IsTheOneCheckedOut()
    {
        Use(
            [
                PickerData.Local("main", "origin/main", 0, 0, null),
                PickerData.Local("um", "upstream/main", 0, 0, null),
            ]);

        await kit.BranchActions.CheckoutRemoteAsync("upstream/main");

        Assert.Equal(["checkout um"], kit.Branches.Calls);
        Assert.Empty(kit.Dialogs.Choices);
        Assert.Empty(kit.Sync.Fetches);
    }

    [Fact]
    public async Task WhenTheSameNamedBranchAndAnotherBothTrackIt_TheSameNamedOneWins()
    {
        Use(
            [
                PickerData.Local("main", "upstream/main", 0, 0, null),
                PickerData.Local("aaa", "upstream/main", 0, 0, null),
            ]);

        await kit.BranchActions.CheckoutRemoteAsync("upstream/main");

        Assert.Equal(["checkout main"], kit.Branches.Calls);
    }

    [Fact]
    public async Task ASameNamedLocalBranchThatTracksTheRemoteBranch_IsJustCheckedOut()
    {
        await kit.BranchActions.CheckoutRemoteAsync("origin/topic");

        Assert.Equal(["checkout topic"], kit.Branches.Calls);
        Assert.Empty(kit.Dialogs.Choices);
        Assert.Empty(kit.Sync.Fetches);
    }

    [Fact]
    public async Task ARemoteBranchWithNoLocalBranchOfThatName_StillAsksOnceThenTracks()
    {
        Use([PickerData.Local("main", "origin/main", 0, 0, null)]);

        await kit.BranchActions.CheckoutRemoteAsync("origin/topic");

        Assert.Single(kit.Dialogs.Confirms);
        Assert.Equal([new SyncFetchRequest("origin", false) { Branch = "topic" }], kit.Sync.Fetches);
        Assert.Equal(["track origin/topic as topic"], kit.Branches.Calls);
    }

    [Fact]
    public async Task WhenFetchingTheRemoteBranchFails_NothingIsCreated_AndTheErrorIsShown()
    {
        Use([PickerData.Local("main", "origin/main", 0, 0, null)]);
        kit.Sync.FetchFailure = new GitError(["git"], 128, "fatal: couldn't find remote ref topic");

        await kit.BranchActions.CheckoutRemoteAsync("origin/topic");

        Assert.Single(kit.Sync.Fetches);
        Assert.Empty(kit.Branches.Calls);
        Assert.Single(kit.Dialogs.Errors);
    }

    [Fact]
    public async Task TheRemotePickerRow_RoutesThroughTheSameCheck()
    {
        using var picker = kit.CreateBranchPicker();
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        picker.SelectTabCommand.Execute(picker.Tabs[1]);
        kit.Dialogs.ChoiceAnswers.Enqueue(null);

        await picker.ActivateCommand.ExecuteAsync(picker.Items.Single(item => item.Row.Id == "upstream/main"));

        Assert.Single(kit.Dialogs.Choices);
        Assert.Empty(kit.Branches.Calls);
    }
}
