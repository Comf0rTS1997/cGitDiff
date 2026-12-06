using cGitDiff.Core.Blame;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Blame;

namespace cGitDiff.Tests.Compare;

/// <summary>Drives the real compare service against temp repositories with the isolated git configuration.</summary>
public sealed class CompareServiceTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameTestKit kit = BlameTestKit.Create();

    public void Dispose()
    {
        repo.Dispose();
    }

    // main: base - onMain; feature: base - featureOne - featureTwo
    private (GitObjectId Base, GitObjectId OnMain, GitObjectId FeatureOne, GitObjectId FeatureTwo) Diverge()
    {
        GitObjectId root = repo.CommitFile("shared.txt", "base\n", "base");
        repo.CheckoutNew("feature");
        GitObjectId featureOne = repo.CommitFile("feature.txt", "f1\n", "feature one");
        GitObjectId featureTwo = repo.CommitFile("feature.txt", "f1\nf2\n", "feature two");
        repo.Checkout("main");
        GitObjectId onMain = repo.CommitFile("main.txt", "m\n", "on main");
        return (root, onMain, featureOne, featureTwo);
    }

    [Fact]
    public async Task The_summary_counts_the_commits_only_one_side_has_and_finds_the_merge_base()
    {
        var (root, onMain, _, featureTwo) = Diverge();
        RepoContext context = await kit.OpenAsync(repo);

        CompareSummary summary = await kit.Compare.GetSummaryAsync(context, new CompareSpec("main", "feature", true), CancellationToken.None);

        Assert.Equal((onMain, featureTwo, root), (summary.From, summary.To, summary.MergeBase));
        Assert.Equal((1, 2), (summary.LeftOnly, summary.RightOnly));
    }

    [Fact]
    public async Task Each_side_lists_only_its_own_commits_newest_first()
    {
        var (_, onMain, featureOne, featureTwo) = Diverge();
        RepoContext context = await kit.OpenAsync(repo);
        CompareSummary summary = await kit.Compare.GetSummaryAsync(context, new CompareSpec("main", "feature", true), CancellationToken.None);

        List<HistoryCommitHeader> left = await kit.SideAsync(context, summary, CompareSide.LeftOnly);
        List<HistoryCommitHeader> right = await kit.SideAsync(context, summary, CompareSide.RightOnly);

        Assert.Equal([onMain], left.Select(commit => commit.Id));
        Assert.Equal([featureTwo, featureOne], right.Select(commit => commit.Id));
    }

    [Fact]
    public async Task Three_dots_list_what_the_second_side_changed_since_the_split_and_two_dots_compare_the_trees()
    {
        Diverge();
        RepoContext context = await kit.OpenAsync(repo);
        CompareSummary summary = await kit.Compare.GetSummaryAsync(context, new CompareSpec("main", "feature", true), CancellationToken.None);

        IReadOnlyList<CompareFile> threeDot = await kit.Compare.GetFilesAsync(context, summary, true, CancellationToken.None);
        IReadOnlyList<CompareFile> twoDot = await kit.Compare.GetFilesAsync(context, summary, false, CancellationToken.None);

        Assert.Equal(["feature.txt"], threeDot.Select(file => file.Change.Path));
        Assert.Equal(["feature.txt", "main.txt"], twoDot.Select(file => file.Change.Path));
    }

    [Fact]
    public async Task The_same_commit_on_both_sides_has_nothing_to_list()
    {
        Diverge();
        RepoContext context = await kit.OpenAsync(repo);

        CompareSummary summary = await kit.Compare.GetSummaryAsync(context, new CompareSpec("main", "main", false), CancellationToken.None);

        Assert.Equal((0, 0), (summary.LeftOnly, summary.RightOnly));
        Assert.Empty(await kit.Compare.GetFilesAsync(context, summary, false, CancellationToken.None));
    }

    [Fact]
    public async Task Unrelated_histories_have_no_merge_base()
    {
        repo.CommitFile("a.txt", "a\n", "root a");
        repo.Git("checkout", "--orphan", "other");
        repo.Git("rm", "-rf", ".");
        repo.CommitFile("b.txt", "b\n", "root b");
        RepoContext context = await kit.OpenAsync(repo);

        CompareSummary summary = await kit.Compare.GetSummaryAsync(context, new CompareSpec("main", "other", true), CancellationToken.None);

        Assert.Null(summary.MergeBase);
        Assert.Equal((1, 1), (summary.LeftOnly, summary.RightOnly));
    }

    [Fact]
    public async Task A_ref_that_does_not_resolve_is_reported_by_name()
    {
        Diverge();
        RepoContext context = await kit.OpenAsync(repo);

        var error = await Assert.ThrowsAsync<BlameRevisionNotFoundException>(() => kit.Compare.GetSummaryAsync(context, new CompareSpec("main", "nope", true), CancellationToken.None));

        Assert.Equal("nope", error.Revision);
    }

    [Fact]
    public async Task A_commit_against_the_files_on_disk_lists_changed_deleted_and_untracked_files_and_no_commits()
    {
        GitObjectId head = repo.CommitFile("keep.txt", "k\n", "base");
        repo.CommitFile("gone.txt", "g\n", "more");
        repo.Write("keep.txt", "k\nchanged\n");
        repo.Delete("gone.txt");
        repo.Write("new/untracked.txt", "u\n");
        RepoContext context = await kit.OpenAsync(repo);

        CompareSummary summary = await kit.Compare.GetSummaryAsync(context, new CompareSpec("HEAD", null, false), CancellationToken.None);
        IReadOnlyList<CompareFile> files = await kit.Compare.GetFilesAsync(context, summary, false, CancellationToken.None);

        Assert.True(summary.IsWorkingTree);
        Assert.Equal(["gone.txt", "keep.txt", "new/untracked.txt"], files.Select(file => file.Change.Path));
        Assert.Equal([false, false, true], files.Select(file => file.IsUntracked));
        Assert.Empty(await kit.SideAsync(context, summary, CompareSide.RightOnly));
        Assert.Equal(new DiffTarget.CommitVsWorkingTree(summary.From.ToString()), summary.TargetFor(false));
    }

    [Fact]
    public async Task The_target_of_a_commit_pair_carries_both_resolved_ids_and_the_dots()
    {
        var (_, onMain, _, featureTwo) = Diverge();
        RepoContext context = await kit.OpenAsync(repo);
        CompareSummary summary = await kit.Compare.GetSummaryAsync(context, new CompareSpec("main", "feature", true), CancellationToken.None);

        Assert.Equal(new DiffTarget.CommitRange(onMain.ToString(), featureTwo.ToString(), true), summary.TargetFor(true));
        Assert.Equal(new DiffTarget.CommitRange(onMain.ToString(), featureTwo.ToString(), false), summary.TargetFor(false));
    }
}
