using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Support;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HugeRepoFixtureShapeTests
{
    private const int MinCommits = 100_000;
    private const int MinMerges = 4_000;
    private const int MinBranches = 80;
    private const int MinTags = 1_000;
    private const int ExpectedStashes = 2;
    private const int ExpectedWorktrees = 3;
    private const int MinReflogOnlyCommits = 12;

    private readonly HugeRepoFixture fixture;
    private readonly ITestOutputHelper output;

    public HugeRepoFixtureShapeTests(HugeRepoFixture fixture, ITestOutputHelper output)
    {
        this.fixture = fixture;
        this.output = output;
    }

    [Fact]
    public void The_repo_has_at_least_a_hundred_thousand_commits_four_thousand_merges_and_the_required_refs()
    {
        int commits = Count("rev-list", "--count", "--branches", "--tags");
        int merges = Count("rev-list", "--merges", "--count", "--branches", "--tags");
        int branches = Lines("for-each-ref", "refs/heads", "--format=%(refname)");
        int tags = Lines("for-each-ref", "refs/tags", "--format=%(refname)");
        output.WriteLine($"commits {commits}, merges {merges}, branches {branches}, tags {tags}");

        Assert.True(commits >= MinCommits, $"commits {commits}");
        Assert.True(merges >= MinMerges, $"merges {merges}");
        Assert.True(branches >= MinBranches, $"branches {branches}");
        Assert.True(tags >= MinTags, $"tags {tags}");
    }

    [Fact]
    public void The_generated_history_matches_the_options_every_time()
    {
        LargeRepoPlan plan = LargeRepoGenerator.Generate(LargeRepoOptions.Huge);

        Assert.Equal(plan.Commits, Count("rev-list", "--count", "--branches", "--tags"));
        Assert.Equal(plan.Tags, Lines("for-each-ref", "refs/tags", "--format=%(refname)"));
    }

    [Fact]
    public void The_repo_has_two_stashes_two_extra_worktrees_and_a_commit_graph()
    {
        Assert.Equal(ExpectedStashes, Lines("stash", "list"));
        Assert.Equal(ExpectedWorktrees, Lines("worktree", "list"));
        Assert.True(File.Exists(Path.Combine(fixture.RepoPath, ".git", "objects", "info", "commit-graph"))
            || Directory.Exists(Path.Combine(fixture.RepoPath, ".git", "objects", "info", "commit-graphs")));
    }

    [Fact]
    public void Some_commits_exist_only_in_a_reflog()
    {
        int reachable = Count("rev-list", "--count", "--all");
        int withReflogs = Count("rev-list", "--count", "--all", "--reflog");
        output.WriteLine($"reachable {reachable}, with reflogs {withReflogs}");

        Assert.True(withReflogs - reachable >= MinReflogOnlyCommits, $"reflog-only commits {withReflogs - reachable}");
    }

    [Fact]
    public async Task The_repo_opens_and_its_worktrees_are_reachable()
    {
        RepoContext main = await fixture.OpenAsync();
        RepoContext linked = await fixture.GitContext.OpenAsync(fixture.WorktreeAPath);
        RepoContext detached = await fixture.GitContext.OpenAsync(fixture.WorktreeBPath);

        Assert.True(main.IsMainWorktree);
        Assert.False(linked.IsMainWorktree);
        Assert.False(detached.IsMainWorktree);
        Assert.Equal(main.CommonDir, linked.CommonDir, ignoreCase: true);
    }

    private int Count(params string[] args)
    {
        return int.Parse(Run(args).Trim());
    }

    private int Lines(params string[] args)
    {
        return Run(args).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private string Run(string[] args)
    {
        GitRequest request = GitRequest.Read(fixture.RepoPath, args);
        return TestAsync.Run(fixture.GitContext.Runner.RunAsync(request, CancellationToken.None)).StdoutText;
    }
}
