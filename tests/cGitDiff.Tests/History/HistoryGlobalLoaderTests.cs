using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalLoaderTests
{
    [Fact]
    public async Task Every_commit_object_of_a_repository_becomes_a_node_with_the_right_highlight_group()
    {
        using TempRepo repo = TempRepo.Init();
        GitObjectId root = repo.CommitFile("a.txt", "1", "root");
        repo.CommitFile("a.txt", "2", "main two");
        repo.Git("checkout", "-b", "feature");
        repo.CommitFile("b.txt", "1", "feature one");
        repo.CommitFile("b.txt", "2", "feature two");
        repo.Git("checkout", "-b", "scratch", "main");
        GitObjectId lost = repo.CommitFile("c.txt", "1", "scratch only");
        repo.Git("checkout", "feature");
        repo.Git("branch", "-D", "scratch");
        repo.Git("tag", "v1", root.ToString());
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, HistoryGlobalRefSet refs) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        string[] expectedSubjects = ["feature two", "feature one", "main two", "root", "scratch only"];
        string[] subjects = Enumerable.Range(0, layout.RowCount).Select(row => layout.Describe(row)!.Subject).Where(subject => subject != "Uncommitted changes").ToArray();
        Assert.Equal(expectedSubjects.Order(), subjects.Order());
        Assert.Equal(HistoryGlobalNodeClass.Lost, ClassOf(layout, lost));
        Assert.Equal(HistoryGlobalNodeClass.Current, ClassOf(layout, repo.Head));
        Assert.Equal(HistoryGlobalNodeClass.Default, ClassOf(layout, root));
        Assert.True(layout.IsComplete);
        Assert.Equal(1, layout.GetLegendCounts().Lost);
        Assert.NotEqual(GitObjectId.Empty, refs.DefaultTipId);
    }

    [Fact]
    public async Task A_stash_is_one_node_beside_its_base_and_its_index_commits_are_not_nodes()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        GitObjectId baseCommit = repo.CommitFile("a.txt", "2", "base");
        repo.CommitFile("a.txt", "3", "newer");
        repo.Git("checkout", "-q", baseCommit.ToString());
        repo.Write("a.txt", "dirty");
        repo.Write("new.txt", "untracked");
        repo.Git("stash", "push", "--include-untracked", "-m", "work in progress");
        repo.Git("checkout", "-q", "main");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, HistoryGlobalRefSet refs) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        Assert.Single(refs.Stashes);
        Assert.Equal(5, layout.RowCount);
        Assert.True(layout.TryGetRow(refs.Stashes[0].Id, out int stashRow));
        Assert.True(layout.TryGetRow(baseCommit, out int baseRow));
        Assert.Equal(stashRow + 1, baseRow);
        Assert.Equal(HistoryGlobalNodeClass.Stash, layout.Describe(stashRow)!.Class);
        Assert.Contains("work in progress", refs.Stashes[0].Message);
        Assert.Null(refs.Stashes[0].Branch);
    }

    [Fact]
    public async Task The_uncommitted_node_sits_directly_before_head()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        repo.CommitFile("a.txt", "2", "tip");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(context, repo.Context);

        Assert.Equal(0, layout.UncommittedRow);
        Assert.Equal(1, layout.HeadRow);
        Assert.Equal(HistoryGlobalNodeClass.Uncommitted, layout.Describe(0)!.Class);
    }

    [Fact]
    public async Task A_repository_without_stashes_has_an_empty_stash_plan()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        var loader = new HistoryGlobalLoader(repo.Context.Clients);

        HistoryGlobalStashPlan plan = await loader.ReadStashesAsync(context, CancellationToken.None);

        Assert.Empty(plan.Entries);
        Assert.Empty(plan.Headers);
    }

    [Fact]
    public async Task The_stash_plan_counts_the_tracked_files_of_every_stash_and_leaves_untracked_ones_out()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "a");
        repo.CommitFile("b.txt", "1", "b");
        repo.Write("a.txt", "2").Write("b.txt", "2");
        repo.Stash("two files");
        repo.Write("a.txt", "3").Write("new.txt", "untracked");
        repo.Git("stash", "push", "--include-untracked", "-m", "one file");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        var loader = new HistoryGlobalLoader(repo.Context.Clients);

        HistoryGlobalStashPlan plan = await loader.ReadStashesAsync(context, CancellationToken.None);

        Assert.Equal([1, 2], plan.Entries.Select(entry => plan.FileCounts[entry.Id]).ToArray());
    }

    [Fact]
    public async Task The_history_stream_can_be_cancelled_before_it_finishes()
    {
        using TempRepo repo = TempRepo.Init();

        for (int i = 0; i < 30; i++)
        {
            repo.CommitEmpty($"commit {i}");
        }

        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var loader = new HistoryGlobalLoader(repo.Context.Clients);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync(context, layout, HistoryGlobalStashPlan.Empty, cancel.Token));
        Assert.False(layout.IsComplete);
    }

    private static HistoryGlobalNodeClass ClassOf(HistoryGlobalLayout layout, GitObjectId id)
    {
        Assert.True(layout.TryGetRow(id, out int row));
        return layout.Describe(row)!.Class;
    }
}
