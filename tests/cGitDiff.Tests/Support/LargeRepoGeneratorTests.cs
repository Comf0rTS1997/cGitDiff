namespace cGitDiff.Tests.Support;

public sealed class LargeRepoGeneratorTests
{
    [Fact]
    public void The_same_options_produce_the_same_stream()
    {
        LargeRepoPlan first = LargeRepoGenerator.Generate(LargeRepoOptions.Small(400));
        LargeRepoPlan second = LargeRepoGenerator.Generate(LargeRepoOptions.Small(400));

        Assert.Equal(first.Stream, second.Stream);
        Assert.Equal(first.Commits, second.Commits);
    }

    [Fact]
    public void A_different_seed_changes_the_stream()
    {
        LargeRepoPlan first = LargeRepoGenerator.Generate(LargeRepoOptions.Small(400));
        LargeRepoPlan second = LargeRepoGenerator.Generate(LargeRepoOptions.Small(400) with { Seed = 99 });

        Assert.NotEqual(first.Stream, second.Stream);
    }

    [Fact]
    public void The_plan_counts_match_what_git_imports()
    {
        LargeRepoPlan plan = LargeRepoGenerator.Generate(LargeRepoOptions.Small(1500));
        using TempRepo repo = TempRepo.Init();

        repo.ImportGeneratedHistory(1500);

        Assert.True(plan.Commits >= 1500);
        Assert.True(plan.Merges > 0);
        Assert.True(plan.Tags > 0);
        Assert.Equal(plan.Commits, int.Parse(repo.Git("rev-list", "--count", "--all")));
        Assert.Equal(plan.Merges, int.Parse(repo.Git("rev-list", "--merges", "--count", "--all")));
        Assert.Equal(plan.Branches, repo.Git("for-each-ref", "refs/heads", "--format=%(refname)").Split('\n').Length);
        Assert.Equal(plan.Tags, repo.Git("for-each-ref", "refs/tags", "--format=%(refname)").Split('\n').Length);
    }

    [Fact]
    public void The_perf_options_promise_the_required_shape()
    {
        LargeRepoOptions perf = LargeRepoOptions.Perf;

        Assert.True(perf.Commits >= 50_000);
        Assert.True(perf.LongLivedBranches + perf.KeptFeatureBranches + 1 >= 40);
        Assert.True(perf.Commits / perf.TagInterval >= 500);
    }
}
