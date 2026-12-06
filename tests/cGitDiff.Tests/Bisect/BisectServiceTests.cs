using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectServiceTests : IDisposable
{
    private readonly BisectTestServices bisect = BisectTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Start_checks_out_the_middle_commit_and_counts_both_sides()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);

        BisectState state = await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        Assert.Equal(BisectPhase.Testing, state.Phase);
        Assert.Equal(ids[5], state.Test);
        Assert.Equal(ids[5], repo.Head);
        Assert.Equal((4, 4, 2), (state.Left, state.Right, state.StepsLeft));
        Assert.Equal(ids[10], state.Bad);
        Assert.Equal(ids[0], state.LastGood);
        Assert.Equal(10, state.Candidates.Count);
        Assert.Equal("main", state.StartedFrom);
    }

    [Fact]
    public async Task Marking_bad_narrows_the_range_to_the_commits_before_the_tested_one()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectState state = await bisect.Service.MarkAsync(context, BisectVerdict.Bad, null, CancellationToken.None);

        Assert.Equal(ids[5], state.Bad);
        Assert.Equal(5, state.Candidates.Count);
        Assert.Equal(ids[2], state.Test);
        Assert.Equal((1, 2, 1), (state.Left, state.Right, state.StepsLeft));
        Assert.False(state.Candidates.Contains(ids[6]));
    }

    [Fact]
    public async Task Marking_good_narrows_the_range_to_the_commits_after_the_tested_one()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectState state = await bisect.Service.MarkAsync(context, BisectVerdict.Good, null, CancellationToken.None);

        Assert.Equal(ids[10], state.Bad);
        Assert.Equal(5, state.Candidates.Count);
        Assert.Equal(ids[5], state.LastGood);
        Assert.Contains(ids[5], state.Goods);
        Assert.Equal(BisectMark.Good, state.MarkOf(ids[5]));
        Assert.False(state.Candidates.Contains(ids[5]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public async Task The_loop_of_marks_ends_on_the_seeded_bad_commit(int firstBad)
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, firstBad);
        RepoContext context = await bisect.OpenAsync(repo);
        BisectState state = await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        state = await bisect.MarkUntilDoneAsync(context, repo, state);

        Assert.Equal(BisectPhase.FirstBadFound, state.Phase);
        Assert.Equal(ids[firstBad], state.FirstBad);
        Assert.Equal(BisectMark.FirstBad, state.MarkOf(ids[firstBad]));
        Assert.True(state.Test.IsEmpty);
        Assert.Equal((0, 0, 0), (state.Left, state.Right, state.StepsLeft));
        Assert.Equal("c" + firstBad, state.HeaderOf(state.FirstBad)!.Subject);
    }

    [Fact]
    public async Task Skipping_every_commit_ends_with_only_skipped_commits_left()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 4, 3);
        RepoContext context = await bisect.OpenAsync(repo);
        BisectState state = await bisect.Service.StartAsync(context, ids[0], ids[4], CancellationToken.None);

        for (int skips = 0; skips < 3; skips++)
        {
            Assert.Equal(BisectPhase.Testing, state.Phase);
            state = await bisect.Service.MarkAsync(context, BisectVerdict.Skip, null, CancellationToken.None);
        }

        Assert.Equal(BisectPhase.SkippedOnly, state.Phase);
        Assert.True(state.Test.IsEmpty);
        Assert.Equal(3, state.Skips.Count);
        Assert.Equal(4, state.Possible.Count);
        Assert.Contains(ids[4], state.Possible);
        Assert.Equal(BisectMark.Skipped, state.MarkOf(ids[2]));
        Assert.True(state.FirstBad.IsEmpty);
    }

    [Fact]
    public async Task Any_commit_in_range_can_be_marked_not_only_the_checked_out_one()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectState state = await bisect.Service.MarkAsync(context, BisectVerdict.Good, ids[3], CancellationToken.None);

        Assert.Equal(ids[3], state.LastGood);
        Assert.False(state.Candidates.Contains(ids[3]));
        Assert.True(state.Candidates.Contains(ids[4]));
        Assert.Equal(7, state.Candidates.Count);
    }

    [Fact]
    public async Task The_last_good_commit_is_the_one_marked_last()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 9);
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);
        await bisect.Service.MarkAsync(context, BisectVerdict.Good, ids[6], CancellationToken.None);

        BisectState state = await bisect.Service.MarkAsync(context, BisectVerdict.Good, ids[2], CancellationToken.None);

        Assert.Equal(ids[2], state.LastGood);
    }

    [Fact]
    public async Task A_bisect_that_is_already_running_is_read_back_by_a_new_reader()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);
        BisectState marked = await bisect.Service.MarkAsync(context, BisectVerdict.Bad, null, CancellationToken.None);
        BisectTestServices afterRestart = new(new GitTestContext());
        RepoContext reopened = await afterRestart.OpenAsync(repo);

        BisectState? read = await afterRestart.Service.ReadAsync(reopened, CancellationToken.None);

        Assert.NotNull(read);
        Assert.True(read.IsSameAs(marked));
        Assert.Equal(marked.Test, read.Test);
        Assert.Equal((marked.Left, marked.Right, marked.StepsLeft), (read.Left, read.Right, read.StepsLeft));
    }

    [Fact]
    public async Task A_worktree_that_is_not_bisecting_reads_as_none()
    {
        BisectScenario.Linear(repo, 3, 2);
        RepoContext context = await bisect.OpenAsync(repo);

        Assert.Null(await bisect.Service.ReadAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_bisect_started_on_the_command_line_with_other_words_is_understood()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        repo.Git("bisect", "start", "--term-old=fast", "--term-new=slow", ids[10].ToString(), ids[0].ToString());
        RepoContext context = await bisect.OpenAsync(repo);

        BisectState? state = await bisect.Service.ReadAsync(context, CancellationToken.None);
        BisectState marked = await bisect.Service.MarkAsync(context, BisectVerdict.Good, null, CancellationToken.None);

        Assert.NotNull(state);
        Assert.Equal(new BisectTerms("fast", "slow"), state.Terms);
        Assert.Equal(ids[10], state.Bad);
        Assert.Equal(ids[5], marked.LastGood);
    }

    [Fact]
    public async Task Ending_goes_back_to_the_branch_and_clears_the_bisect()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectEndResult result = await bisect.Service.EndAsync(context, CancellationToken.None);

        Assert.Equal("main", result.Branch);
        Assert.Equal(BisectStashOutcome.NotUsed, result.Stash);
        Assert.Equal("main", repo.Git("branch", "--show-current"));
        Assert.Equal(ids[10], repo.Head);
        Assert.Null(await bisect.Service.ReadAsync(context, CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(context.GitDir, "BISECT_START")));
    }

    [Fact]
    public async Task Ending_a_bisect_started_on_a_bare_commit_reports_no_branch()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        repo.CheckoutDetached(ids[10].ToString());
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectEndResult result = await bisect.Service.EndAsync(context, CancellationToken.None);

        Assert.Null(result.Branch);
        Assert.Equal(ids[10], repo.Head);
    }

    [Fact]
    public async Task Marking_without_a_bisect_is_refused_in_plain_words()
    {
        BisectScenario.Linear(repo, 3, 2);
        RepoContext context = await bisect.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => bisect.Service.MarkAsync(context, BisectVerdict.Good, null, CancellationToken.None));

        Assert.Equal("This worktree is not bisecting.", error.Message);
    }

    [Fact]
    public async Task Plan_between_two_commits_takes_the_older_one_as_good_whatever_the_order()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);

        BisectPlan forward = await bisect.Service.PlanBetweenAsync(context, ids[2], ids[8], CancellationToken.None);
        BisectPlan backward = await bisect.Service.PlanBetweenAsync(context, ids[8], ids[2], CancellationToken.None);

        Assert.Equal(ids[2], forward.Good.Id);
        Assert.Equal(ids[8], forward.Bad.Id);
        Assert.Equal(5, forward.InBetween);
        Assert.Equal(2, forward.Steps);
        Assert.Equal((forward.Good.Id, forward.Bad.Id, forward.InBetween, forward.Steps), (backward.Good.Id, backward.Bad.Id, backward.InBetween, backward.Steps));
    }

    [Fact]
    public async Task Plan_between_commits_on_different_lines_is_refused()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 4, 3);
        repo.CheckoutDetached(ids[2].ToString());
        GitObjectId side = repo.CommitFile("side.txt", "side\n", "side");
        RepoContext context = await bisect.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => bisect.Service.PlanBetweenAsync(context, side, ids[4], CancellationToken.None));

        Assert.Contains("not on one line of history", error.Message);
    }

    [Fact]
    public async Task Plan_is_refused_for_the_same_commit_for_neighbours_and_for_a_reversed_pair()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 4, 3);
        RepoContext context = await bisect.OpenAsync(repo);

        GitError same = await Assert.ThrowsAsync<GitError>(() => bisect.Service.PlanAsync(context, ids[2], ids[2], CancellationToken.None));
        GitError neighbours = await Assert.ThrowsAsync<GitError>(() => bisect.Service.PlanAsync(context, ids[2], ids[3], CancellationToken.None));
        GitError reversed = await Assert.ThrowsAsync<GitError>(() => bisect.Service.PlanAsync(context, ids[3], ids[1], CancellationToken.None));

        Assert.Equal("Pick two different commits.", same.Message);
        Assert.StartsWith("There is nothing between", neighbours.Message);
        Assert.Contains("is not an ancestor of", reversed.Message);
    }

    [Fact]
    public async Task Plan_and_start_are_refused_while_a_bisect_or_another_operation_is_running()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        GitError plan = await Assert.ThrowsAsync<GitError>(() => bisect.Service.PlanAsync(context, ids[0], ids[10], CancellationToken.None));
        GitError start = await Assert.ThrowsAsync<GitError>(() => bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None));

        Assert.Equal("A bisect is already running in this worktree.", plan.Message);
        Assert.Equal(plan.Message, start.Message);
    }

    [Fact]
    public async Task Plan_is_refused_in_the_middle_of_a_merge()
    {
        repo.CreateMergeConflict("m.txt", "side");
        GitObjectId head = repo.Head;
        RepoContext context = await bisect.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => bisect.Service.PlanAsync(context, head, head, CancellationToken.None));

        Assert.Equal("Finish or abort the merge first.", error.Message);
    }

    [Fact]
    public async Task The_first_bad_commit_is_found_through_a_merge()
    {
        GitObjectId root = repo.CommitFile("f.txt", "root\n", "root");
        repo.CheckoutNew("side");
        repo.CommitFile("side1.txt", "1\n", "s1");
        GitObjectId introduced = repo.CommitFile(BisectScenario.BadFile, "bad\n", "s2 introduces the bug");
        repo.CommitFile("side3.txt", "3\n", "s3");
        repo.Checkout("main");
        repo.CommitFile("m1.txt", "1\n", "m1");
        repo.CommitFile("m2.txt", "2\n", "m2");
        repo.Merge("side", true);
        GitObjectId tip = repo.CommitFile("m3.txt", "3\n", "m3");
        RepoContext context = await bisect.OpenAsync(repo);
        BisectState state = await bisect.Service.StartAsync(context, root, tip, CancellationToken.None);

        state = await bisect.MarkUntilDoneAsync(context, repo, state);

        Assert.Equal(introduced, state.FirstBad);
    }

    [Fact]
    public async Task A_start_that_git_refuses_puts_the_stash_back_and_leaves_no_bisect()
    {
        BisectScenario.Linear(repo, 4, 3);
        repo.Write("f.txt", "my work\n");
        repo.Write("untracked.txt", "new\n");
        RepoContext context = await bisect.OpenAsync(repo);
        GitObjectId unknown = GitObjectId.Parse(new string('a', GitObjectId.Sha1HexLength));

        await Assert.ThrowsAsync<GitError>(() => bisect.Service.StartAsync(context, unknown, repo.Head, CancellationToken.None));

        Assert.Equal("my work\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
        Assert.True(File.Exists(Path.Combine(repo.Path, "untracked.txt")));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
        Assert.Null(await bisect.Service.ReadAsync(context, CancellationToken.None));
    }
}
