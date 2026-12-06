using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalReplayPlanRepoTests
{
    [Fact]
    public async Task A_real_repository_with_a_stash_and_a_reflog_only_commit_replays_every_parent_before_its_children()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        GitObjectId baseCommit = repo.CommitFile("a.txt", "2", "base");
        repo.CommitFile("a.txt", "3", "newer");
        repo.Git("checkout", "-q", baseCommit.ToString());
        repo.Write("a.txt", "dirty");
        repo.Git("stash", "push", "-m", "work in progress");
        repo.Git("checkout", "-q", "-b", "scratch");
        GitObjectId lost = repo.CommitFile("c.txt", "1", "scratch only");
        repo.Git("checkout", "-q", "main");
        repo.Git("branch", "-D", "scratch");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, HistoryGlobalRefSet refs) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);
        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);

        HistoryGlobalReplayPlanFixture.AssertWellFormed(layout, plan);
        AssertParentsFirst(repo, layout, plan);
        Assert.True(layout.TryGetRow(lost, out _));
        Assert.True(layout.TryGetRow(refs.Stashes[0].Id, out int stashRow));
        Assert.True(layout.TryGetRow(baseCommit, out int baseRow));
        Assert.True(layout.TryGetRow(repo.Head, out int headRow));
        Assert.True(layout.TryGetRow(HistoryGlobalIds.Uncommitted, out int uncommittedRow));
        Assert.True(plan.RankOf(stashRow) > plan.RankOf(baseRow));
        Assert.Equal(layout.RowCount - 1, plan.Count);
        Assert.Equal(HistoryGlobalReplayPlan.NotInPlan, plan.RankOf(uncommittedRow));

        layout.SetUncommitted(HistoryGlobalReplayPlanFixture.Dirty);
        HistoryGlobalReplayPlan dirtyPlan = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);

        Assert.Equal(layout.RowCount, dirtyPlan.Count);
        Assert.True(dirtyPlan.RankOf(uncommittedRow) > dirtyPlan.RankOf(headRow));
    }

    [Fact]
    public async Task A_repository_with_merges_replays_every_parent_before_its_children()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        repo.CheckoutNew("feature");
        repo.CommitFile("b.txt", "1", "feature one");
        repo.CommitFile("b.txt", "2", "feature two");
        repo.Checkout("main");
        repo.CommitFile("a.txt", "2", "main two");
        repo.Merge("feature", true);
        repo.CommitFile("a.txt", "3", "after the merge");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);
        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);

        HistoryGlobalReplayPlanFixture.AssertWellFormed(layout, plan);
        AssertParentsFirst(repo, layout, plan);
    }

    private static void AssertParentsFirst(TempRepo repo, HistoryGlobalLayout layout, HistoryGlobalReplayPlan plan)
    {
        string listing = repo.Git("rev-list", "--parents", "--branches", "--tags", "--reflog", "HEAD");
        int checkedLinks = 0;

        foreach (string line in listing.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] ids = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (!layout.TryGetRow(GitObjectId.Parse(ids[0]), out int childRow))
            {
                continue;
            }

            foreach (string parentId in ids.Skip(1))
            {
                if (layout.TryGetRow(GitObjectId.Parse(parentId), out int parentRow))
                {
                    Assert.True(plan.RankOf(parentRow) < plan.RankOf(childRow), $"{ids[0]} is replayed before its parent {parentId}.");
                    checkedLinks++;
                }
            }
        }

        Assert.True(checkedLinks > 0);
    }
}
