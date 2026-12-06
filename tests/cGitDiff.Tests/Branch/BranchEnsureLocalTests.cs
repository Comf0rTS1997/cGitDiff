using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;

namespace cGitDiff.Tests.Pickers;

/// <summary>Getting a local branch for a remote one reuses a tracker, or fetches the branch and creates one without switching to it.</summary>
public sealed class BranchEnsureLocalTests : IDisposable
{
    private readonly PickerTestKit kit = new();

    public BranchEnsureLocalTests()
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
            [PickerData.Remote("origin/main"), PickerData.Remote("upstream/main"), PickerData.Remote("upstream/docs"), PickerData.Remote("origin/topic"), PickerData.Remote("origin/feature")],
            "topic");
        var repo = kit.Workspace.Repo ?? kit.Focus("repo");
        TestAsync.Run(kit.RefCache.RefreshAsync(repo, CancellationToken.None));
    }

    [Fact]
    public async Task ALocalBranchThatTracksTheRemoteBranch_IsReturned_WithoutAskingFetchingOrCreating()
    {
        var local = await kit.BranchActions.EnsureLocalAsync("origin/topic");

        Assert.Equal("topic", local);
        Assert.Empty(kit.Dialogs.Confirms);
        Assert.Empty(kit.Dialogs.Choices);
        Assert.Empty(kit.Sync.Fetches);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task ATrackerUnderAnotherName_IsReturned()
    {
        Use([PickerData.Local("main", "origin/main", 0, 0, null), PickerData.Local("um", "upstream/main", 0, 0, null)]);

        var local = await kit.BranchActions.EnsureLocalAsync("upstream/main");

        Assert.Equal("um", local);
        Assert.Empty(kit.Sync.Fetches);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task AFreeName_AfterConfirming_FetchesTheBranch_ThenCreatesItTrackingWithoutSwitching()
    {
        var local = await kit.BranchActions.EnsureLocalAsync("origin/feature");

        Assert.Equal("feature", local);
        var confirm = Assert.Single(kit.Dialogs.Confirms);
        Assert.Equal("Create", confirm.ConfirmText);
        Assert.DoesNotContain("switch", confirm.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([new SyncFetchRequest("origin", false) { Branch = "feature" }], kit.Sync.Fetches);
        Assert.Equal(["create feature origin/feature Track checkout=False"], kit.Branches.Calls);
    }

    [Fact]
    public async Task CancellingTheConfirm_ReturnsNothing_AndChangesNothing()
    {
        kit.Dialogs.ConfirmResult = false;

        var local = await kit.BranchActions.EnsureLocalAsync("origin/feature");

        Assert.Null(local);
        Assert.Empty(kit.Sync.Fetches);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task WhenTheFetchFails_NothingIsCreated_AndTheErrorIsShown()
    {
        kit.Sync.FetchFailure = new GitError(["git"], 128, "fatal: couldn't find remote ref feature");

        var local = await kit.BranchActions.EnsureLocalAsync("origin/feature");

        Assert.Null(local);
        Assert.Empty(kit.Branches.Calls);
        Assert.Single(kit.Dialogs.Errors);
    }

    [Fact]
    public async Task TheNewBranch_IsInTheRefCache_ByTheTimeItIsReturned()
    {
        kit.Branches.AfterCreate = name => kit.Refs.Refs = kit.Refs.Refs with { Branches = [.. kit.Refs.Refs.Branches, PickerData.Local(name, "origin/feature", 0, 0, null)] };

        var local = await kit.BranchActions.EnsureLocalAsync("origin/feature");

        Assert.Contains(kit.RefCache.Latest!.Branches, branch => branch.Name == local);
        Assert.Equal(local, kit.BranchActions.TrackingBranchOf("origin/feature")?.Name);
    }

    [Fact]
    public async Task ATakenName_ChoosingAnotherName_FetchesThenCreatesUnderThatName()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(0);
        kit.Dialogs.PromptAnswer = "upstream-main";

        var local = await kit.BranchActions.EnsureLocalAsync("upstream/main");

        Assert.Equal("upstream-main", local);
        Assert.DoesNotContain("checked out", Assert.Single(kit.Dialogs.Choices).Choices[1].Description, StringComparison.Ordinal);
        Assert.Equal([new SyncFetchRequest("upstream", false) { Branch = "main" }], kit.Sync.Fetches);
        Assert.Equal(["create upstream-main upstream/main Track checkout=False"], kit.Branches.Calls);
    }

    [Fact]
    public async Task ATakenName_ChoosingToRetrack_OnlySetsTheUpstream_WithoutFetchingOrCheckingOut()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(1);

        var local = await kit.BranchActions.EnsureLocalAsync("upstream/main");

        Assert.Equal("main", local);
        Assert.Equal(["upstream main upstream/main"], kit.Branches.Calls);
        Assert.Empty(kit.Sync.Fetches);
    }

    [Fact]
    public async Task ATakenName_CancellingTheChoice_ReturnsNothing()
    {
        kit.Dialogs.ChoiceAnswers.Enqueue(null);

        var local = await kit.BranchActions.EnsureLocalAsync("upstream/docs");

        Assert.Null(local);
        Assert.Empty(kit.Sync.Fetches);
        Assert.Empty(kit.Branches.Calls);
    }
}
