using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

public sealed class HistoryLogServiceTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly HistoryServiceHarness harness = HistoryServiceHarness.Create(GitTestContext.Shared);

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task The_stream_sends_batches_of_five_hundred_and_marks_the_last()
    {
        repo.ImportGeneratedHistory(1200);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        int expected = int.Parse(repo.Git("rev-list", "--count", "HEAD"));

        List<HistoryCommitBatch> batches = await harness.StreamAsync(context, new HistoryLogQuery());

        Assert.Equal(expected, batches.Sum(batch => batch.Commits.Length));
        Assert.All(batches.SkipLast(1), batch => Assert.False(batch.IsLast));
        Assert.True(batches[^1].IsLast);
        Assert.All(batches.SkipLast(1), batch => Assert.Equal(HistoryCommitBatch.BatchSize, batch.Commits.Length));
    }

    [Fact]
    public async Task A_history_of_exactly_one_batch_ends_with_an_empty_last_batch()
    {
        repo.ImportGeneratedHistory(700);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitBatch> batches = await harness.StreamAsync(context, new HistoryLogQuery { MaxCount = HistoryCommitBatch.BatchSize });

        Assert.Equal(2, batches.Count);
        Assert.Equal(HistoryCommitBatch.BatchSize, batches[0].Commits.Length);
        Assert.False(batches[0].IsLast);
        Assert.Empty(batches[1].Commits);
        Assert.True(batches[1].IsLast);
    }

    [Fact]
    public async Task The_stream_comes_out_in_topo_order_with_children_before_parents()
    {
        BuildBranchyHistory();
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> commits = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs });

        var positions = commits.Select((commit, index) => (commit.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);

        foreach (HistoryCommitHeader commit in commits)
        {
            Assert.All(commit.Parents, parent => Assert.True(positions[parent] > positions[commit.Id]));
        }
    }

    [Fact]
    public async Task The_head_scope_skips_commits_only_other_branches_reach()
    {
        BuildBranchyHistory();
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> head = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.Head });
        List<HistoryCommitHeader> all = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs });

        Assert.Contains(head, commit => commit.Subject == "feature work");
        Assert.DoesNotContain(head, commit => commit.Subject == "unmerged work");
        Assert.DoesNotContain(head, commit => commit.Subject == "tagged only");
        Assert.Contains(all, commit => commit.Subject == "unmerged work");
        Assert.Contains(all, commit => commit.Subject == "tagged only");
    }

    [Fact]
    public async Task All_refs_reaches_a_commit_only_a_detached_worktree_points_at()
    {
        repo.CommitFile("a.txt", "1", "base");
        repo.CommitFile("b.txt", "2", "second");
        string worktree = repo.WorktreePath("detached-wt");
        repo.Git("worktree", "add", "--detach", worktree, "HEAD");
        repo.GitIn(worktree, "commit", "--allow-empty", "-m", "only the worktree has this");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> all = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs });

        Assert.Contains(all, commit => commit.Subject == "only the worktree has this");
    }

    [Fact]
    public async Task Stashes_join_an_all_refs_query_only_when_requested()
    {
        repo.CommitFile("a.txt", "1", "base");
        repo.Write("a.txt", "changed");
        repo.Stash("parked");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> without = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs });
        List<HistoryCommitHeader> with = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs, IncludeStashes = true });

        Assert.DoesNotContain(without, commit => commit.Subject.Contains("parked"));
        Assert.Contains(with, commit => commit.Subject.Contains("parked"));
    }

    [Fact]
    public async Task All_refs_alone_shows_no_stash_commits_and_no_reflog_leftovers_and_an_extra_tip_adds_only_its_own_commit()
    {
        repo.CommitFile("a.txt", "1", "kept");
        repo.CommitFile("b.txt", "2", "before the amend");
        repo.Git("commit", "--amend", "--allow-empty", "-m", "after the amend");
        GitObjectId lost = repo.CommitFile("c.txt", "3", "about to be lost");
        repo.Git("reset", "--hard", "HEAD~1");
        repo.Write("a.txt", "dirty");
        repo.Stash("parked");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> plain = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs });
        List<HistoryCommitHeader> withTip = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.AllRefs, Refs = [lost.ToString()] });

        Assert.Equal(["after the amend", "kept"], plain.Select(commit => commit.Subject).Order().ToArray());
        Assert.Equal(["about to be lost", "after the amend", "kept"], withTip.Select(commit => commit.Subject).Order().ToArray());
    }

    [Fact]
    public async Task Reflog_only_commits_stream_alone_when_every_ref_is_excluded()
    {
        repo.CommitFile("a.txt", "1", "kept");
        GitObjectId lost = repo.CommitFile("b.txt", "2", "about to be lost");
        repo.Git("reset", "--hard", "HEAD~1");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> only = await harness.StreamAllAsync(context, new HistoryLogQuery { Scope = HistoryLogScope.Refs, Refs = [lost.ToString()], ExcludeAllRefs = true });

        Assert.Equal([lost], only.Select(commit => commit.Id).ToArray());
    }

    [Fact]
    public async Task Message_search_is_literal_and_ignores_case()
    {
        repo.CommitFile("a.txt", "1", "Fix the (parser)");
        repo.CommitFile("b.txt", "2", "Add feature");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> hits = await harness.StreamAllAsync(context, new HistoryLogQuery { Grep = "FIX THE (PARSER)" });

        Assert.Equal(["Fix the (parser)"], hits.Select(commit => commit.Subject).ToArray());
    }

    [Fact]
    public async Task Author_search_matches_name_or_email()
    {
        repo.CommitFile("a.txt", "1", "by default author");
        repo.Git("-c", "user.name=Other Person", "-c", "user.email=other@example.org", "commit", "--allow-empty", "-m", "by someone else");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> byName = await harness.StreamAllAsync(context, new HistoryLogQuery { Author = "other person" });
        List<HistoryCommitHeader> byEmail = await harness.StreamAllAsync(context, new HistoryLogQuery { Author = "other@example.org" });

        Assert.Equal(["by someone else"], byName.Select(commit => commit.Subject).ToArray());
        Assert.Equal(["by someone else"], byEmail.Select(commit => commit.Subject).ToArray());
    }

    [Fact]
    public async Task A_path_filter_follows_a_rename_when_asked()
    {
        repo.CommitFile("old.txt", "line one\nline two\nline three\n", "create");
        repo.Rename("old.txt", "new.txt");
        repo.Commit("rename");
        repo.CommitFile("new.txt", "line one\nline two changed\nline three\n", "edit");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> plain = await harness.StreamAllAsync(context, new HistoryLogQuery { Path = "new.txt" });
        List<HistoryCommitHeader> followed = await harness.StreamAllAsync(context, new HistoryLogQuery { Path = "new.txt", FollowRenames = true });

        Assert.DoesNotContain(plain, commit => commit.Subject == "create");
        Assert.Contains(followed, commit => commit.Subject == "create");
    }

    [Fact]
    public async Task A_pickaxe_search_finds_the_commit_that_changed_the_text()
    {
        repo.CommitFile("a.txt", "alpha\n", "first");
        repo.CommitFile("a.txt", "alpha\nneedle\n", "adds the needle");
        repo.CommitFile("b.txt", "other\n", "unrelated");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        List<HistoryCommitHeader> hits = await harness.StreamAllAsync(context, new HistoryLogQuery { PickaxeText = "needle" });

        Assert.Equal(["adds the needle"], hits.Select(commit => commit.Subject).ToArray());
    }

    [Fact]
    public async Task Cancelling_stops_the_stream_with_a_cancellation()
    {
        repo.ImportGeneratedHistory(1200);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (HistoryCommitBatch batch in harness.Service.StreamAsync(context, new HistoryLogQuery(), cancellation.Token))
            {
                Assert.NotEmpty(batch.Commits);
                await cancellation.CancelAsync();
            }
        });
    }

    [Fact]
    public async Task A_header_is_read_by_any_revision_and_null_when_it_does_not_exist()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1", "first");
        repo.CommitFile("b.txt", "2", "second");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        HistoryCommitHeader? byRelative = await harness.Service.GetHeaderAsync(context, "HEAD~1", CancellationToken.None);
        HistoryCommitHeader? missing = await harness.Service.GetHeaderAsync(context, "no-such-ref", CancellationToken.None);

        Assert.Equal(first, byRelative?.Id);
        Assert.Equal("first", byRelative?.Subject);
        Assert.Null(missing);
    }

    [Fact]
    public async Task Resolve_peels_tags_and_returns_null_for_unknown_revisions()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1", "first");
        repo.AnnotatedTag("v1", "release one");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        GitObjectId? viaTag = await harness.Service.ResolveAsync(context, "v1", CancellationToken.None);
        GitObjectId? viaPrefix = await harness.Service.ResolveAsync(context, first.ToShortString(8), CancellationToken.None);
        GitObjectId? unknown = await harness.Service.ResolveAsync(context, "does-not-exist", CancellationToken.None);

        Assert.Equal(first, viaTag);
        Assert.Equal(first, viaPrefix);
        Assert.Null(unknown);
    }

    [Fact]
    public async Task Ancestry_is_answered_both_ways()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1", "first");
        GitObjectId second = repo.CommitFile("b.txt", "2", "second");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);

        Assert.True(await harness.Service.IsAncestorAsync(context, first, second, CancellationToken.None));
        Assert.False(await harness.Service.IsAncestorAsync(context, second, first, CancellationToken.None));
    }

    private void BuildBranchyHistory()
    {
        repo.CommitFile("a.txt", "1", "base");
        repo.CheckoutNew("feature");
        repo.CommitFile("f.txt", "f", "feature work");
        repo.Checkout("main");
        repo.CommitFile("m.txt", "m", "main work");
        repo.Merge("feature", true);
        repo.BranchAt("other", "HEAD~2");
        repo.Checkout("other");
        repo.CommitFile("o.txt", "o", "unmerged work");
        repo.Checkout("main");
        repo.CheckoutDetached("HEAD");
        repo.CommitFile("t.txt", "t", "tagged only");
        repo.Tag("keep");
        repo.Checkout("main");
    }
}
