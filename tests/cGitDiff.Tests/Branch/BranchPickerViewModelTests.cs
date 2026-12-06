using cGitDiff.AppModes;
using cGitDiff.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Picker;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Pickers;

public sealed class BranchPickerViewModelTests : IDisposable
{
    private readonly PickerTestKit kit = new();
    private readonly BranchPickerViewModel picker;

    public BranchPickerViewModelTests()
    {
        picker = kit.CreateBranchPicker();
        kit.Refs.Refs = PickerData.Refs(
            [
                PickerData.Local("main", "origin/main", 0, 0, null),
                PickerData.Local("develop", "origin/develop", 2, 1, null),
                PickerData.Local("feature/local-only"),
                PickerData.Local("hotfix", null, 0, 0, ElsewherePath),
            ],
            [PickerData.Remote("origin/main"), PickerData.Remote("origin/develop"), PickerData.Remote("origin/feature/x"), PickerData.Remote("origin/HEAD")],
            "main");
    }

    private static string ElsewherePath => Path.Combine(Path.GetTempPath(), "repo-hotfix");

    public void Dispose()
    {
        picker.Dispose();
        kit.Dispose();
    }

    private async Task OpenAsync()
    {
        kit.Focus("repo");
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
    }

    private PickerItem ItemOf(string name)
    {
        return picker.Items.Single(item => item.Row.Id == name);
    }

    [Fact]
    public async Task TheButton_ShowsTheBranch_TheLockOfAProtectedOne_AndNamesTheUpstreamInItsTooltip()
    {
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("develop", "origin/develop", 2, 1, null)], [], "develop");
        kit.Focus("repo");

        await picker.ReloadAsync();

        Assert.Equal("develop", picker.Label);
        Assert.True(picker.IsHeadProtected);
        Assert.Contains("tracks origin/develop", picker.ButtonToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABranchWithoutAnUpstream_HasNoUpstreamInItsTooltip_AndNoLock()
    {
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("feature/x")], [], "feature/x");
        kit.Focus("repo");

        await picker.ReloadAsync();

        Assert.DoesNotContain("tracks", picker.ButtonToolTip, StringComparison.Ordinal);
        Assert.False(picker.IsHeadProtected);
    }

    [Fact]
    public async Task TheButton_CarriesTheUpstreamTheAheadBehindText_AndNoUpstreamOnlyWhenThereIsNone()
    {
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("develop", "origin/develop", 2, 1, null), PickerData.Local("feature/x")], [], "develop");
        kit.Focus("repo");
        await picker.ReloadAsync();

        Assert.True(picker.HasUpstream);
        Assert.Equal("origin/develop", picker.Upstream);
        Assert.Equal("\u21912 \u21931", picker.AheadBehind);
        Assert.True(picker.HasAheadBehind);
        Assert.False(picker.ShowNoUpstream);

        kit.Refs.Refs = PickerData.Refs([PickerData.Local("develop", "origin/develop", 2, 1, null), PickerData.Local("feature/x")], [], "feature/x");
        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await picker.ReloadAsync();

        Assert.False(picker.HasUpstream);
        Assert.False(picker.HasAheadBehind);
        Assert.True(picker.ShowNoUpstream);
    }

    [Fact]
    public async Task AnUpstreamThatWasDeletedOnTheServer_IsMarkedGone_WithoutAheadBehind()
    {
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("feature/y", "origin/feature/y", 0, 0, null, true)], [], "feature/y");
        kit.Focus("repo");

        await picker.ReloadAsync();

        Assert.Equal("origin/feature/y (gone)", picker.Upstream);
        Assert.False(picker.HasAheadBehind);
        Assert.False(picker.ShowNoUpstream);
    }

    [Fact]
    public async Task ADetachedHead_ShowsTheShortId()
    {
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("main")], [], null);
        kit.Focus("repo");

        await picker.ReloadAsync();

        Assert.StartsWith("detached ", picker.Label, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opening_ListsTheLocalBranchesInOrder_AndSelectsTheCurrentOne()
    {
        await OpenAsync();

        Assert.True(picker.IsOpen);
        Assert.Equal(["develop", "feature/local-only", "hotfix", "main"], picker.Items.Select(item => item.Row.Id));
        Assert.Equal("main", picker.SelectedItem!.Row.Id);
        Assert.True(picker.SelectedItem.Row.IsCurrent);
    }

    [Fact]
    public async Task ALocalRow_CarriesTheUpstreamDot_TheLock_AndTheAheadBehindText()
    {
        await OpenAsync();

        var develop = ItemOf("develop").Row;
        Assert.True(develop.ShowsUpstreamBadge);
        Assert.Contains(develop.Badges, badge => badge.Text == "↑2 ↓1");
        Assert.Contains(develop.Badges, badge => badge.HasIcon);
        Assert.False(ItemOf("feature/local-only").Row.ShowsUpstreamBadge);
    }

    [Fact]
    public async Task ABranchCheckedOutInAnotherWorktree_ShowsItsFolder_AndSaysAClickSwitchesThere()
    {
        await OpenAsync();

        var hotfix = ItemOf("hotfix").Row;

        Assert.Contains(hotfix.Badges, badge => badge.Text == "repo-hotfix");
        Assert.Contains("switches the window", hotfix.ToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TypingInTheFilter_NarrowsTheList_SelectsTheFirstMatch_AndHighlightsIt()
    {
        await OpenAsync();

        picker.Filter = "FEAT";

        var item = Assert.Single(picker.Items);
        Assert.Equal("feature/local-only", item.Row.Id);
        Assert.Equal(0, item.MatchStart);
        Assert.Equal(4, item.MatchLength);
        Assert.Same(item, picker.SelectedItem);
    }

    [Fact]
    public async Task AFilterWithNoMatch_SaysSo()
    {
        await OpenAsync();

        picker.Filter = "zzz";

        Assert.True(picker.IsEmpty);
        Assert.Contains("zzz", picker.EmptyMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheArrowKeys_MoveTheSelection_AndStopAtTheEnds()
    {
        await OpenAsync();
        picker.Filter = string.Empty;

        picker.MoveDownCommand.Execute(null);
        Assert.Equal(picker.Items[^1], picker.SelectedItem);
        picker.MoveUpCommand.Execute(null);
        Assert.Equal("hotfix", picker.SelectedItem!.Row.Id);
        for (var step = 0; step < 10; step++)
        {
            picker.MoveUpCommand.Execute(null);
        }

        Assert.Equal("develop", picker.SelectedItem.Row.Id);
    }

    [Fact]
    public async Task TheRemotesTab_ListsRemoteBranches_ShowsTheTrackingLocalOne_AndSkipsTheRemoteHead()
    {
        await OpenAsync();

        picker.SelectTabCommand.Execute(picker.Tabs[1]);

        Assert.Equal(["origin/develop", "origin/feature/x", "origin/main"], picker.Items.Select(item => item.Row.Id));
        Assert.Contains(ItemOf("origin/develop").Row.Badges, badge => badge.Text == "develop");
        Assert.Empty(ItemOf("origin/feature/x").Row.Badges);
        Assert.True(ItemOf("origin/main").Row.IsCurrent);
    }

    [Fact]
    public async Task SwitchingTab_KeepsTheTypedFilter_AndTypingAndTheArrowKeysKeepWorkingOnTheNewList()
    {
        await OpenAsync();
        picker.Filter = "feature";

        picker.SelectTabCommand.Execute(picker.Tabs[1]);

        Assert.Equal("feature", picker.Filter);
        Assert.Equal(["origin/feature/x"], picker.Items.Select(item => item.Row.Id));
        Assert.True(picker.IsOpen);

        picker.Filter = "orig";
        Assert.Equal(["origin/develop", "origin/feature/x", "origin/main"], picker.Items.Select(item => item.Row.Id));
        picker.MoveDownCommand.Execute(null);
        Assert.Equal("origin/feature/x", picker.SelectedItem!.Row.Id);
        await picker.ActivateCommand.ExecuteAsync(null);
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public async Task ClickingTheCurrentBranch_ChangesNothing_ButStillClosesThePicker()
    {
        await OpenAsync();

        await picker.ActivateCommand.ExecuteAsync(ItemOf("main"));

        Assert.False(picker.IsOpen);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task ClickingAnotherBranch_ChecksItOut_AndClosesThePicker()
    {
        await OpenAsync();

        await picker.ActivateCommand.ExecuteAsync(ItemOf("develop"));

        Assert.False(picker.IsOpen);
        Assert.Equal(["checkout develop"], kit.Branches.Calls);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Kind == ToastKind.Success);
    }

    [Fact]
    public async Task ClickingABranchCheckedOutElsewhere_SwitchesTheWindow_InsteadOfCheckingItOutTwice()
    {
        await OpenAsync();

        await picker.ActivateCommand.ExecuteAsync(ItemOf("hotfix"));

        Assert.Equal([ElsewherePath], kit.Windows.Focused);
        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task EnterOnTheSelectedRow_ActivatesIt()
    {
        await OpenAsync();
        picker.Filter = "develop";

        await picker.ActivateCommand.ExecuteAsync(null);

        Assert.Equal(["checkout develop"], kit.Branches.Calls);
    }

    [Fact]
    public async Task ClickingARemoteBranchWithoutALocalOne_AsksThenChecksOutAndTracks()
    {
        await OpenAsync();
        picker.SelectTabCommand.Execute(picker.Tabs[1]);

        await picker.ActivateCommand.ExecuteAsync(ItemOf("origin/feature/x"));

        Assert.Single(kit.Dialogs.Confirms);
        Assert.Equal(["track origin/feature/x as feature/x"], kit.Branches.Calls);
    }

    [Fact]
    public async Task DecliningTheTrackQuestion_ChecksNothingOut()
    {
        await OpenAsync();
        picker.SelectTabCommand.Execute(picker.Tabs[1]);
        kit.Dialogs.ConfirmResult = false;

        await picker.ActivateCommand.ExecuteAsync(ItemOf("origin/feature/x"));

        Assert.Empty(kit.Branches.Calls);
    }

    [Fact]
    public async Task ClickingARemoteBranchThatAlreadyHasALocalOne_JustChecksTheLocalOneOut()
    {
        await OpenAsync();
        picker.SelectTabCommand.Execute(picker.Tabs[1]);

        await picker.ActivateCommand.ExecuteAsync(ItemOf("origin/develop"));

        Assert.Empty(kit.Dialogs.Confirms);
        Assert.Equal(["checkout develop"], kit.Branches.Calls);
    }

    [Fact]
    public async Task OpeningAnotherPicker_ClosesThisOne()
    {
        await OpenAsync();
        using var worktrees = kit.CreateWorktreePicker();

        worktrees.OpenCommand.Execute(null);

        Assert.False(picker.IsOpen);
        Assert.True(worktrees.IsOpen);
    }

    [Fact]
    public async Task TheSameButtonAgain_ClosesThePicker()
    {
        await OpenAsync();

        picker.ToggleCommand.Execute(null);

        Assert.False(picker.IsOpen);
    }

    [Fact]
    public async Task InBisectMode_ThePickerIsUnavailable_AndWillNotOpen()
    {
        kit.Focus("repo");
        await picker.ReloadAsync();

        kit.Gate.SetMode(AppMode.Bisect);
        picker.OpenCommand.Execute(null);

        Assert.False(picker.IsAvailable);
        Assert.False(picker.IsOpen);
        Assert.Equal(AppModeGate.BisectDisabledReason, picker.UnavailableReason);
    }

    [Fact]
    public async Task TheButtonTooltip_SaysWhyItIsDisabled_AndNamesTheUpstreamOtherwise()
    {
        kit.Focus("repo");
        await picker.ReloadAsync();
        Assert.Contains("tracks origin/main", picker.ButtonToolTip, StringComparison.Ordinal);

        kit.Gate.SetMode(AppMode.Bisect);

        Assert.Equal(AppModeGate.BisectDisabledReason, picker.ButtonToolTip);
    }

    [Fact]
    public async Task EveryRowTooltip_StartsWithTheFullName()
    {
        await OpenAsync();

        Assert.StartsWith("develop", ItemOf("develop").ToolTip, StringComparison.Ordinal);
        Assert.Contains("Tracks origin/develop", ItemOf("develop").ToolTip, StringComparison.Ordinal);
        Assert.Contains("Local only", ItemOf("feature/local-only").ToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutARepository_ThePickerIsUnavailable()
    {
        Assert.False(picker.IsAvailable);

        picker.OpenCommand.Execute(null);

        Assert.False(picker.IsOpen);
    }

    [Fact]
    public async Task ARefsChange_ReloadsTheButton_WhileThePickerIsClosed()
    {
        kit.Focus("repo");
        await picker.ReloadAsync();
        kit.Refs.Refs = PickerData.Refs([PickerData.Local("renamed")], [], "renamed");

        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await picker.ReloadAsync();

        Assert.Equal("renamed", picker.Label);
    }

    [Fact]
    public async Task AWorkingTreeChange_DoesNotReadTheRefsAgain()
    {
        kit.Focus("repo");
        await picker.ReloadAsync();
        var reads = kit.Refs.Reads;

        kit.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);

        Assert.Equal(reads, kit.Refs.Reads);
    }
}
