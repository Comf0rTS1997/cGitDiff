using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Menus;
using cGitDiff.Picker;
using cGitDiff.Windowing;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

public sealed class BranchMenuTests : IDisposable
{
    private static readonly string ElsewherePath = Path.Combine(Path.GetTempPath(), "repo-hotfix");

    private readonly PickerTestKit kit = new();
    private readonly BranchRefMenuContributor branchItems;
    private readonly WorktreeRefMenuContributor worktreeItems;

    public BranchMenuTests()
    {
        kit.Refs.Refs = PickerData.Refs(
            [
                PickerData.Local("main", "origin/main", 0, 0, null),
                PickerData.Local("feature/x"),
                PickerData.Local("hotfix", null, 0, 0, ElsewherePath),
            ],
            [PickerData.Remote("origin/feature/y")],
            "main");
        var repo = kit.Focus("repo");
        TestAsync.Run(kit.RefCache.RefreshAsync(repo, CancellationToken.None));
        branchItems = new BranchRefMenuContributor(kit.RefCache, kit.BranchActions, new WindowingPageAccess());
        worktreeItems = new WorktreeRefMenuContributor(kit.RefCache, kit.WorktreeActions, kit.BranchActions);
    }

    public void Dispose()
    {
        kit.Dispose();
    }

    private MenuRefContext Context(MenuRefKind kind, string name)
    {
        return new MenuRefContext(kit.Workspace.Repo!, kind, name, PickerData.Id(1));
    }

    private static MenuItemModel Find(IEnumerable<MenuItemModel> items, string headerStart)
    {
        return items.Single(item => item.Header.StartsWith(headerStart, StringComparison.Ordinal));
    }

    [Fact]
    public void ALocalBranchMenu_HasEveryBranchAction_InTheDocumentedGroups()
    {
        var items = branchItems.GetItems(Context(MenuRefKind.LocalBranch, "feature/x"));

        Assert.Equal(
            ["Checkout", "New branch from here…", "Merge feature/x into main…", "Rebase main onto feature/x…", "Push", "Rename…", "Show in history", "Delete…"],
            items.Select(item => item.Header));
        Assert.True(Find(items, "Delete").IsDanger);
        Assert.Equal(PickerRefMenuGroups.Remove, Find(items, "Delete").Group);
    }

    [Fact]
    public void TheCurrentBranch_CannotBeCheckedOutMergedOrRebasedOntoItself()
    {
        var items = branchItems.GetItems(Context(MenuRefKind.LocalBranch, "main"));

        Assert.False(Find(items, "Checkout").IsEnabled);
        Assert.False(Find(items, "Merge").IsEnabled);
        Assert.False(Find(items, "Rebase").IsEnabled);
        Assert.True(Find(items, "Push").IsEnabled);
    }

    [Fact]
    public void ABranchCheckedOutElsewhere_OffersTheWorktreeSwitch_AndCannotBeDeleted()
    {
        var items = branchItems.GetItems(Context(MenuRefKind.LocalBranch, "hotfix"));

        Assert.Equal("Switch to worktree repo-hotfix", items[0].Header);
        var delete = Find(items, "Delete");
        Assert.False(delete.IsEnabled);
        Assert.Contains(ElsewherePath, delete.DisabledReason, StringComparison.Ordinal);
    }

    [Fact]
    public void ARemoteBranchMenu_HasTheRemoteActions_IncludingDeleteOnTheServer()
    {
        var items = branchItems.GetItems(Context(MenuRefKind.RemoteBranch, "origin/feature/y"));

        Assert.Equal(
            ["Checkout and track", "New branch from here…", "Merge into main…", "Rebase main onto origin/feature/y…", "Show in history", "Delete on server…"],
            items.Select(item => item.Header));
        Assert.True(Find(items, "Delete").IsDanger);
        Assert.Equal(PickerRefMenuGroups.Share, Find(items, "Show in history").Group);
    }

    [Fact]
    public void ARemoteBranchMenu_InAWindowThatCannotOpenPages_LeavesOutShowInHistory()
    {
        var access = new WindowingPageAccess();
        access.Restrict(kit.Navigator, kit.Toasts);
        var standalone = new BranchRefMenuContributor(kit.RefCache, kit.BranchActions, access);

        var items = standalone.GetItems(Context(MenuRefKind.RemoteBranch, "origin/feature/y"));

        Assert.DoesNotContain(items, item => item.Header == "Show in history");
    }

    [Fact]
    public void ATagMenu_GetsNothingFromTheBranchContributors()
    {
        Assert.Empty(branchItems.GetItems(Context(MenuRefKind.Tag, "v1")));
        Assert.Empty(worktreeItems.GetItems(Context(MenuRefKind.Tag, "v1")));
    }

    [Fact]
    public void TheWorktreeContributor_AddsNewWorktreeFromThisBranch_ExceptWhereTheBranchIsCheckedOut()
    {
        var free = Assert.Single(worktreeItems.GetItems(Context(MenuRefKind.LocalBranch, "feature/x")));
        var taken = Assert.Single(worktreeItems.GetItems(Context(MenuRefKind.LocalBranch, "hotfix")));

        Assert.True(free.IsEnabled);
        Assert.False(taken.IsEnabled);
        Assert.Equal(PickerRefMenuGroups.Switch, free.Group);
    }

    [Fact]
    public void TheWorktreeContributor_OnARemoteBranch_IsDisabledOnlyWhileItsTrackingBranchIsCheckedOut()
    {
        var untracked = Assert.Single(worktreeItems.GetItems(Context(MenuRefKind.RemoteBranch, "origin/feature/y")));
        Assert.True(untracked.IsEnabled);
        Assert.Equal("New worktree from this branch…", untracked.Header);

        kit.Refs.Refs = PickerData.Refs([PickerData.Local("hot", "origin/hotfix", 0, 0, ElsewherePath)], [PickerData.Remote("origin/hotfix")], "main");
        TestAsync.Run(kit.RefCache.RefreshAsync(kit.Workspace.Repo!, CancellationToken.None));

        var taken = Assert.Single(worktreeItems.GetItems(Context(MenuRefKind.RemoteBranch, "origin/hotfix")));
        Assert.False(taken.IsEnabled);
        Assert.Equal($"Already checked out in {ElsewherePath}", taken.DisabledReason);
    }

    [Fact]
    public async Task TheRemoteWorktreeItem_FetchesAndCreatesTheTrackingBranch_ThenOpensAddWorktreeOnIt()
    {
        kit.Branches.AfterCreate = name => kit.Refs.Refs = kit.Refs.Refs with { Branches = [.. kit.Refs.Refs.Branches, PickerData.Local(name, "origin/feature/y", 0, 0, null)] };
        string? chosen = null;
        kit.Dialogs.FillCustom = content => chosen = ((WorktreeAddDialogViewModel)content).SelectedBranch;
        kit.Dialogs.CustomResult = false;
        var item = Assert.Single(worktreeItems.GetItems(Context(MenuRefKind.RemoteBranch, "origin/feature/y")));

        await ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

        Assert.Equal([new SyncFetchRequest("origin", false) { Branch = "feature/y" }], kit.Sync.Fetches);
        Assert.Equal(["create feature/y origin/feature/y Track checkout=False"], kit.Branches.Calls);
        Assert.Equal("feature/y", chosen);
        Assert.Empty(kit.Worktrees.Calls);
    }

    [Fact]
    public async Task TheRemoteWorktreeItem_WhenTheConfirmIsCancelled_OpensNoDialog()
    {
        kit.Dialogs.ConfirmResult = false;
        var item = Assert.Single(worktreeItems.GetItems(Context(MenuRefKind.RemoteBranch, "origin/feature/y")));

        await ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

        Assert.Empty(kit.Sync.Fetches);
        Assert.Empty(kit.Dialogs.Customs);
    }

    [Fact]
    public void MergingEveryContributor_KeepsTheGroupsTogether_AndPutsLaterContributionsLast()
    {
        var compare = new MenuItemModel { Header = "Compare with main", Group = "compare", Order = 100 };
        var context = Context(MenuRefKind.LocalBranch, "feature/x");

        var merged = MenuMerger.Merge(branchItems.GetItems(context).Concat(worktreeItems.GetItems(context)).Concat([compare]));

        var headers = merged.Select(item => item.IsSeparator ? "|" : item.Header).ToList();
        Assert.Equal(
            ["Checkout", "New branch from here…", "New worktree from this branch…", "|", "Merge feature/x into main…", "Rebase main onto feature/x…", "|", "Push", "Rename…", "Show in history", "|", "Delete…", "|", "Compare with main"],
            headers);
    }

    [Fact]
    public async Task ThePickerMenu_AggregatesEveryContributor_AndEachItemClosesThePickerFirst()
    {
        using var picker = kit.CreateBranchPicker(branchItems, worktreeItems, new FixedContributor());
        await picker.ReloadAsync();
        picker.OpenCommand.Execute(null);
        await picker.ReloadAsync();
        var item = picker.Items.Single(candidate => candidate.Row.Id == "feature/x");

        var menu = picker.BuildMenuFor(item);

        Assert.Contains(menu, entry => entry.Header == "Compare with feature/x");
        var checkout = menu.Single(entry => entry.Header == "Checkout");
        checkout.Command!.Execute(null);
        Assert.False(picker.IsOpen);
        await PickerWait.UntilAsync(() => kit.Branches.Calls.Count > 0);
        Assert.Equal(["checkout feature/x"], kit.Branches.Calls);
    }

    [Fact]
    public void TheCommitMenu_GetsCreateBranchHereAndNewWorktreeHere_ForOneCommit_AndNothingForTwo()
    {
        var branch = new BranchCommitMenuContributor(kit.BranchActions, kit.Gate);
        var worktree = new WorktreeCommitMenuContributor(kit.WorktreeActions, kit.Gate);
        var one = new MenuCommitContext(kit.Workspace.Repo!, [PickerData.Id(5)], PickerData.Id(1));
        var two = new MenuCommitContext(kit.Workspace.Repo!, [PickerData.Id(5), PickerData.Id(6)], PickerData.Id(1));

        var merged = MenuMerger.Merge(branch.GetItems(one).Concat(worktree.GetItems(one)));

        Assert.Equal(["Create branch here…", "New worktree here…"], merged.Select(item => item.Header));
        Assert.Empty(branch.GetItems(two));
        Assert.Empty(worktree.GetItems(two));
    }

    [Fact]
    public void TheCreateBranchHereItem_IsDisabledWithTheReason_WhileBisecting()
    {
        var branch = new BranchCommitMenuContributor(kit.BranchActions, kit.Gate);
        var one = new MenuCommitContext(kit.Workspace.Repo!, [PickerData.Id(5)], PickerData.Id(1));
        Assert.True(Assert.Single(branch.GetItems(one)).IsEnabled);

        kit.Gate.SetMode(AppMode.Bisect);

        MenuItemModel item = Assert.Single(branch.GetItems(one));
        Assert.False(item.IsEnabled);
        Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason);
    }

    [Fact]
    public void TheNewWorktreeHereItem_IsDisabledWithTheReason_WhileBisecting()
    {
        var worktree = new WorktreeCommitMenuContributor(kit.WorktreeActions, kit.Gate);
        var one = new MenuCommitContext(kit.Workspace.Repo!, [PickerData.Id(5)], PickerData.Id(1));
        Assert.True(Assert.Single(worktree.GetItems(one)).IsEnabled);

        kit.Gate.SetMode(AppMode.Bisect);

        MenuItemModel item = Assert.Single(worktree.GetItems(one));
        Assert.False(item.IsEnabled);
        Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason);
    }

    private sealed class FixedContributor : IMenuRefContributor
    {
        public IReadOnlyList<MenuItemModel> GetItems(MenuRefContext context)
        {
            return [new MenuItemModel { Header = $"Compare with {context.Name}", Group = "compare", Order = 100 }];
        }
    }
}
