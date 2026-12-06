using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryRefIndexTests
{
    private static readonly DateTimeOffset Date = DateTimeOffset.UnixEpoch;

    private static readonly RepoContext Repo = new(Path.Combine(Path.GetTempPath(), "main-tree"), Path.Combine(Path.GetTempPath(), "main-tree", ".git"), Path.Combine(Path.GetTempPath(), "main-tree", ".git"), true, "main-tree");

    private static GitObjectId Id(string name) => HistoryTestGraph.IdOf(name);

    private static LocalBranchInfo Local(string name, string commit, bool current, string? upstream, string? worktree)
    {
        return new LocalBranchInfo(name, Id(commit), current, upstream, 0, 0, false, worktree, Date);
    }

    private static HistoryRefIndex Build(RepoRefs refs, params RepoWorktreeInfo[] worktrees)
    {
        return HistoryRefIndex.Build(refs, worktrees, Repo);
    }

    [Fact]
    public void The_current_branch_comes_first_and_carries_the_head_pill_kind()
    {
        var refs = new RepoRefs(
            [Local("feature", "a", false, null, null), Local("main", "a", true, null, Repo.WorktreeRoot)],
            [],
            [new TagInfo("v1", Id("a"), Id("a"), false, string.Empty, Date)],
            new RepoHeadInfo("main", Id("a")),
            null);

        IReadOnlyList<HistoryRefPill> pills = Build(refs).PillsOf(Id("a"));

        Assert.Equal(["main", "feature", "v1"], pills.Select(pill => pill.Text).ToArray());
        Assert.Equal(HistoryRefPillKind.CurrentBranch, pills[0].Kind);
        Assert.Equal(HistoryRefPillKind.LocalBranch, pills[1].Kind);
        Assert.Equal(HistoryRefPillKind.Tag, pills[2].Kind);
    }

    [Fact]
    public void A_remote_branch_on_the_commit_of_its_tracking_local_folds_into_the_local_pill()
    {
        var refs = new RepoRefs(
            [Local("main", "a", true, "origin/main", null)],
            [new RemoteBranchInfo("origin/main", "origin", Id("a"), Date), new RemoteBranchInfo("origin/other", "origin", Id("a"), Date)],
            [],
            new RepoHeadInfo("main", Id("a")),
            null);

        IReadOnlyList<HistoryRefPill> pills = Build(refs).PillsOf(Id("a"));

        Assert.Equal(["main", "origin/other"], pills.Select(pill => pill.Text).ToArray());
        Assert.Equal("origin/main", pills[0].SyncedRemote);
        Assert.True(pills[0].HasSyncedRemote);
        Assert.Null(pills[1].SyncedRemote);
    }

    [Fact]
    public void A_remote_branch_ahead_of_its_local_stays_a_pill_of_its_own()
    {
        var refs = new RepoRefs(
            [Local("main", "a", true, "origin/main", null)],
            [new RemoteBranchInfo("origin/main", "origin", Id("b"), Date)],
            [],
            new RepoHeadInfo("main", Id("a")),
            null);

        HistoryRefIndex index = Build(refs);

        Assert.Single(index.PillsOf(Id("a")));
        Assert.Equal(HistoryRefPillKind.RemoteBranch, index.PillsOf(Id("b"))[0].Kind);
    }

    [Fact]
    public void A_tag_sits_on_the_commit_it_peels_to()
    {
        var refs = new RepoRefs([], [], [new TagInfo("v2", Id("tag-object"), Id("commit"), true, "Release", Date)], new RepoHeadInfo("main", GitObjectId.Empty), null);

        HistoryRefIndex index = Build(refs);

        Assert.Equal("v2", index.PillsOf(Id("commit"))[0].Text);
        Assert.Empty(index.PillsOf(Id("tag-object")));
        Assert.True(index.IsTip(Id("commit")));
    }

    [Fact]
    public void A_branch_checked_out_in_another_worktree_shows_the_folder()
    {
        string other = Path.Combine(Path.GetTempPath(), "other-tree");
        var refs = new RepoRefs([Local("work", "a", false, null, other)], [], [], new RepoHeadInfo("main", Id("z")), null);

        HistoryRefPill pill = Build(refs).PillsOf(Id("a")).Single();

        Assert.Equal(HistoryRefPillKind.OtherWorktree, pill.Kind);
        Assert.Contains("other-tree", pill.Text, StringComparison.Ordinal);
        Assert.Equal("work", pill.RefName);
        Assert.True(pill.HasMenu);
    }

    [Fact]
    public void A_detached_head_gets_a_pill_and_so_does_a_detached_worktree()
    {
        string other = Path.Combine(Path.GetTempPath(), "detached-tree");
        var refs = new RepoRefs([], [], [], new RepoHeadInfo(null, Id("here")), null);
        var worktree = new RepoWorktreeInfo(other, Id("there"), null, true, false, false, null, false, null, false, true);

        HistoryRefIndex index = Build(refs, worktree);

        Assert.Equal(HistoryRefPillKind.DetachedHead, index.PillsOf(Id("here"))[0].Kind);
        HistoryRefPill otherPill = index.PillsOf(Id("there")).Single();
        Assert.Equal(HistoryRefPillKind.OtherWorktree, otherPill.Kind);
        Assert.False(otherPill.HasMenu);
    }

    [Fact]
    public void Remote_names_come_from_the_remote_branches()
    {
        var refs = new RepoRefs(
            [],
            [new RemoteBranchInfo("origin/a", "origin", Id("a"), Date), new RemoteBranchInfo("origin/b", "origin", Id("b"), Date), new RemoteBranchInfo("fork/a", "fork", Id("a"), Date)],
            [],
            new RepoHeadInfo("main", GitObjectId.Empty),
            null);

        Assert.Equal(["origin", "fork"], Build(refs).RemoteNames.ToArray());
    }

    [Fact]
    public void A_row_with_many_pills_shows_three_and_counts_the_rest()
    {
        HistoryCommitStore store = new HistoryTestGraph().Add("a").ToStore();
        var layout = new HistoryGraphLayout(HistoryGraphLayoutOptions.Default);
        layout.Extend(store);
        RepoRefs refs = new(
            [Local("main", "a", true, null, null)],
            [new RemoteBranchInfo("origin/x", "origin", Id("a"), Date), new RemoteBranchInfo("origin/y", "origin", Id("a"), Date)],
            [new TagInfo("v1", Id("a"), Id("a"), false, string.Empty, Date), new TagInfo("v2", Id("a"), Id("a"), false, string.Empty, Date)],
            new RepoHeadInfo("main", Id("a")),
            null);
        var context = new HistoryRowContext(store, layout, Build(refs), TimeProvider.System, new Core.Bisect.BisectInactiveSession());

        var row = new HistoryRowViewModel(context, 0);

        Assert.Equal(3, row.VisiblePills.Count);
        Assert.Equal("+2", row.OverflowText);
        Assert.Contains("v2", row.OverflowTooltip, StringComparison.Ordinal);
        Assert.True(row.IsHead);
    }
}
