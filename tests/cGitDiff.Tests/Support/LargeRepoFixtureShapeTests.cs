using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Support;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class LargeRepoFixtureShapeTests
{
    private readonly LargeRepoFixture fixture;
    private readonly ITestOutputHelper output;

    public LargeRepoFixtureShapeTests(LargeRepoFixture fixture, ITestOutputHelper output)
    {
        this.fixture = fixture;
        this.output = output;
    }

    [Fact]
    public void The_repo_has_at_least_fifty_thousand_commits_two_thousand_merges_and_the_required_refs()
    {
        int commits = Count("rev-list", "--count", "--all");
        int merges = Count("rev-list", "--merges", "--count", "--all");
        int branches = Lines("for-each-ref", "refs/heads", "--format=%(refname)");
        int tags = Lines("for-each-ref", "refs/tags", "--format=%(refname)");
        output.WriteLine($"commits {commits}, merges {merges}, branches {branches}, tags {tags}");

        Assert.True(commits >= 50_000, $"commits {commits}");
        Assert.True(merges >= 2_000, $"merges {merges}");
        Assert.True(branches >= 40, $"branches {branches}");
        Assert.True(tags >= 500, $"tags {tags}");
    }

    [Fact]
    public void The_repo_has_a_stash_two_extra_worktrees_and_a_commit_graph()
    {
        Assert.Equal(1, Lines("stash", "list"));
        Assert.Equal(3, Lines("worktree", "list"));
        Assert.True(File.Exists(Path.Combine(fixture.RepoPath, ".git", "objects", "info", "commit-graph"))
            || Directory.Exists(Path.Combine(fixture.RepoPath, ".git", "objects", "info", "commit-graphs")));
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

    [Fact]
    public void The_same_generator_options_give_the_same_commit_count_every_time()
    {
        LargeRepoPlan plan = LargeRepoGenerator.Generate(LargeRepoOptions.Perf);
        int commits = Count("rev-list", "--count", "--branches", "--tags");

        Assert.Equal(plan.Commits, commits);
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
