using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Picker;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

public sealed class WorktreePickerViewModelTests : IDisposable
{
    private readonly WorktreeRepoFixture fixture = new();
    private readonly WorktreePickerViewModel picker;

    public WorktreePickerViewModelTests()
    {
        picker = fixture.Kit.CreateWorktreePicker();
    }

    private PickerTestKit Kit => fixture.Kit;

    public void Dispose()
    {
        picker.Dispose();
        fixture.Dispose();
    }

    private async Task OpenAsync()
    {
        fixture.FocusMain();
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
    }

    private PickerItem ItemOf(string path)
    {
        return picker.Items.Single(item => item.Row.Id == path);
    }

    private static string Header(MenuItemModel item)
    {
        return item.IsSeparator ? "|" : item.Header;
    }

    [Fact]
    public async Task TheRows_ShowMainWorktree_TheFolderNames_AndMarkTheFocusedOneCurrent()
    {
        await OpenAsync();

        Assert.Equal(["main worktree", "wt", "gone"], picker.Items.Select(item => item.Row.Label));
        Assert.True(ItemOf(fixture.MainPath).Row.IsCurrent);
        Assert.Equal(fixture.MainPath, picker.SelectedItem!.Row.Id);
    }

    [Fact]
    public async Task ARow_ShowsTheBranch_TheChangeCount_AndTheUnfinishedOperation()
    {
        Kit.Status.SetChanges(fixture.LinkedPath, "a", "b", "c");
        File.WriteAllText(Path.Combine(fixture.Linked.GitDir, "MERGE_HEAD"), PickerData.Id(7).ToString());

        await OpenAsync();

        var badges = ItemOf(fixture.LinkedPath).Row.Badges;
        Assert.Contains(badges, badge => !badge.IsJoined && badge.Text == "feature");
        Assert.Contains(badges, badge => badge.IsJoined && !badge.IsWarning && badge.Text == "3 changed");
        Assert.Contains(badges, badge => badge.IsJoined && badge.IsWarning && badge.Text == "merge");
    }

    [Fact]
    public async Task AMissingFolder_IsADisabledRow_ThatIsStillClickableForItsMenu()
    {
        await OpenAsync();

        var gone = ItemOf(fixture.MissingPath).Row;

        Assert.True(gone.IsDisabled);
        Assert.Contains(gone.Badges, badge => !badge.IsWarning && badge.Text == "folder missing");
        Assert.NotEmpty(picker.BuildMenuFor(ItemOf(fixture.MissingPath)));
    }

    [Fact]
    public async Task TheFilter_AlsoMatchesTheBranchOfAWorktree()
    {
        await OpenAsync();

        picker.Filter = "feature";

        Assert.Equal(fixture.LinkedPath, Assert.Single(picker.Items).Row.Id);
    }

    [Fact]
    public async Task ClickingAnotherWorktree_SwitchesTheWindowThere_AndClosesThePicker()
    {
        await OpenAsync();

        await picker.ActivateCommand.ExecuteAsync(ItemOf(fixture.LinkedPath));

        Assert.Equal([fixture.LinkedPath], Kit.Windows.Focused);
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public async Task ClickingTheCurrentWorktree_OrAMissingOne_SwitchesNothing()
    {
        await OpenAsync();

        await picker.ActivateCommand.ExecuteAsync(ItemOf(fixture.MainPath));
        await picker.ActivateCommand.ExecuteAsync(ItemOf(fixture.MissingPath));

        Assert.Empty(Kit.Windows.Focused);
    }

    [Fact]
    public async Task TheButton_ShowsTheFocusedWorktree_AndHowManyOthersHoldWork()
    {
        Kit.Status.SetChanges(fixture.LinkedPath, "a");
        fixture.FocusMain();
        await picker.ReloadAsync();

        Assert.Equal("main worktree", picker.Label);
        Assert.Equal(1, picker.BadgeCount);
        Assert.True(picker.HasBadge);

        fixture.FocusLinked();
        await picker.ReloadAsync();

        Assert.Equal("wt", picker.Label);
        Assert.Equal(0, picker.BadgeCount);
    }

    [Fact]
    public async Task TheBadge_FollowsTheLightPoll_WithoutOpeningThePicker()
    {
        fixture.FocusMain();
        await picker.ReloadAsync();
        Assert.Equal(0, picker.BadgeCount);
        Kit.Status.SetChanges(fixture.LinkedPath, "a");

        await Kit.Monitor.RefreshAsync(false, CancellationToken.None);

        Assert.Equal(1, picker.BadgeCount);
        Assert.True(picker.HasBadge);
    }

    [Fact]
    public async Task TheBadge_GoesAwayAgain_WhenTheOtherWorktreeIsCleanAtTheNextPoll()
    {
        Kit.Status.SetChanges(fixture.LinkedPath, "a");
        fixture.FocusMain();
        await picker.ReloadAsync();
        Assert.Equal(1, picker.BadgeCount);
        Kit.Status.SetChanges(fixture.LinkedPath);

        await Kit.Monitor.RefreshAsync(false, CancellationToken.None);

        Assert.Equal(0, picker.BadgeCount);
        Assert.False(picker.HasBadge);
    }

    [Fact]
    public async Task AnOpenPicker_ShowsTheNewChangeCountOfARow_WhenThePollFindsOne()
    {
        await OpenAsync();
        Assert.DoesNotContain(ItemOf(fixture.LinkedPath).Row.Badges, badge => badge.Text.EndsWith("changed", StringComparison.Ordinal));
        Kit.Status.SetChanges(fixture.LinkedPath, "a", "b");

        await Kit.Monitor.RefreshAsync(false, CancellationToken.None);

        Assert.Contains(ItemOf(fixture.LinkedPath).Row.Badges, badge => badge.Text == "2 changed");
        Assert.Same(ItemOf(fixture.MainPath), picker.SelectedItem);
    }

    [Fact]
    public async Task ADisposedPicker_NoLongerListensToThePoll()
    {
        fixture.FocusMain();
        await picker.ReloadAsync();
        picker.Dispose();
        Kit.Status.SetChanges(fixture.LinkedPath, "a");

        await Kit.Monitor.RefreshAsync(false, CancellationToken.None);

        Assert.Equal(0, picker.BadgeCount);
    }

    [Fact]
    public async Task TheMenuOfAnotherWorktree_OffersANewWindow_ButTheActiveOneDoesNot()
    {
        await OpenAsync();

        var other = picker.BuildMenuFor(ItemOf(fixture.LinkedPath)).Select(Header).ToList();
        var current = picker.BuildMenuFor(ItemOf(fixture.MainPath)).Select(Header).ToList();

        Assert.Contains("Open in a new cGitDiff window", other);
        Assert.DoesNotContain("Open in a new cGitDiff window", current);
        Assert.Contains("Lock…", other);
        Assert.Contains("Move…", other);
        Assert.Contains("Remove…", other);
    }

    [Fact]
    public async Task TheMainWorktreeMenu_ExplainsItCannotBeMovedLockedOrRemoved()
    {
        await OpenAsync();

        var menu = picker.BuildMenuFor(ItemOf(fixture.MainPath));

        Assert.DoesNotContain(menu, item => item.Header is "Remove…" or "Lock…" or "Move…");
        Assert.Contains(menu, item => item.Header.Contains("main worktree cannot", StringComparison.Ordinal) && !item.IsEnabled);
    }

    [Fact]
    public async Task AMissingWorktreeMenu_OffersRepairAndPrune_AndNoSwitch()
    {
        await OpenAsync();

        var menu = picker.BuildMenuFor(ItemOf(fixture.MissingPath));

        Assert.False(menu.Single(item => item.Header == "Switch to this worktree").IsEnabled);
        Assert.Contains(menu, item => item.Header == "Repair");
        Assert.Contains(menu, item => item.Header == "Prune…");
        Assert.DoesNotContain(menu, item => item.Header == "Remove…");
    }

    [Fact]
    public async Task ALockedWorktreeMenu_OffersUnlock_AndDisablesRemoveWithAReason()
    {
        Kit.WorktreeList.Worktrees[1] = PickerData.Worktree(fixture.LinkedPath, "feature", false, true, true);
        await OpenAsync();

        var menu = picker.BuildMenuFor(ItemOf(fixture.LinkedPath));

        Assert.Contains(menu, item => item.Header == "Unlock");
        var remove = menu.Single(item => item.Header == "Remove…");
        Assert.False(remove.IsEnabled);
        Assert.Equal("Unlock it first", remove.DisabledReason);
    }

    [Fact]
    public async Task Explorer_AndTerminal_GoThroughTheLauncher_AndClosePicker()
    {
        await OpenAsync();
        var menu = picker.BuildMenuFor(ItemOf(fixture.LinkedPath));

        menu.Single(item => item.Header == "Reveal in File Explorer").Command!.Execute(null);
        menu.Single(item => item.Header == "Open terminal here").Command!.Execute(null);

        Assert.Equal([$"explorer {fixture.LinkedPath}", $"terminal {fixture.LinkedPath}"], Kit.Launcher.Calls);
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public async Task ARefsChange_ReloadsTheList_ButAWorkingTreeChangeDoesNot()
    {
        await OpenAsync();
        Kit.WorktreeList.Worktrees.Add(PickerData.Worktree(Path.Combine(fixture.MainPath, "..", "added"), "added", false, false, false));

        Kit.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.Equal(3, picker.Items.Count);

        Kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await PickerWait.UntilAsync(() => picker.Items.Count == 4);
    }
}
