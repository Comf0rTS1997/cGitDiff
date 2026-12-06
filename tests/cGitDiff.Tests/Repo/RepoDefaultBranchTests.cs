using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

/// <summary>The one rule for the default branch, on hand-made branch lists.</summary>
public sealed class RepoDefaultBranchTests
{
    private static readonly GitObjectId Id = GitObjectId.Parse(new string('a', GitObjectId.Sha1HexLength));
    private static readonly DateTimeOffset When = DateTimeOffset.UnixEpoch;

    [Fact]
    public void A_remote_head_that_points_at_an_existing_branch_beats_the_fallback_names()
    {
        string? resolved = RepoDefaultBranch.Resolve(["refs/remotes/origin/main"], [Local("develop")], [Remote("origin", "main")]);

        Assert.Equal("refs/remotes/origin/main", resolved);
    }

    [Fact]
    public void A_remote_head_that_points_at_nothing_is_ignored()
    {
        string? resolved = RepoDefaultBranch.Resolve(["refs/remotes/origin/gone"], [Local("master"), Local("develop")], []);

        Assert.Equal("refs/heads/develop", resolved);
    }

    [Fact]
    public void The_remote_head_of_origin_wins_over_the_head_of_another_remote()
    {
        string? resolved = RepoDefaultBranch.Resolve(["refs/remotes/upstream/trunk", "refs/remotes/origin/main"], [], [Remote("upstream", "trunk"), Remote("origin", "main")]);

        Assert.Equal("refs/remotes/origin/main", resolved);
    }

    [Theory]
    [InlineData("develop,main,master", "refs/heads/develop")]
    [InlineData("main,master", "refs/heads/main")]
    [InlineData("master", "refs/heads/master")]
    [InlineData("trunk", null)]
    public void Without_a_remote_head_the_fallback_is_develop_then_main_then_master(string names, string? expected)
    {
        LocalBranchInfo[] branches = [.. names.Split(',').Select(Local)];

        Assert.Equal(expected, RepoDefaultBranch.Resolve([], branches, []));
    }

    [Fact]
    public void A_remote_only_develop_beats_a_local_master_and_origin_is_preferred_among_remotes()
    {
        string? resolved = RepoDefaultBranch.Resolve([], [Local("master")], [Remote("upstream", "develop"), Remote("origin", "develop")]);

        Assert.Equal("refs/remotes/origin/develop", resolved);
    }

    [Fact]
    public void A_local_branch_wins_over_a_remote_one_of_the_same_name()
    {
        string? resolved = RepoDefaultBranch.Resolve([], [Local("main")], [Remote("origin", "main")]);

        Assert.Equal("refs/heads/main", resolved);
    }

    [Fact]
    public void Resolving_a_snapshot_again_gives_the_same_answer_as_the_parser_gave()
    {
        var refs = new RepoRefs([Local("main")], [Remote("origin", "develop")], [], new RepoHeadInfo("main", Id), "refs/remotes/origin/develop");

        Assert.Equal("refs/remotes/origin/develop", RepoDefaultBranch.Resolve(refs));
    }

    [Theory]
    [InlineData("develop", "refs/heads/develop")]
    [InlineData("main", "refs/heads/main")]
    [InlineData("origin/main", "refs/remotes/origin/main")]
    [InlineData("release", "refs/remotes/origin/release")]
    public void A_configured_name_that_matches_a_branch_beats_the_remote_head_and_the_fallback(string configured, string expected)
    {
        LocalBranchInfo[] locals = [Local("develop"), Local("main")];
        RemoteBranchInfo[] remotes = [Remote("origin", "main"), Remote("origin", "release")];

        Assert.Equal(expected, RepoDefaultBranch.Resolve(["refs/remotes/origin/main"], locals, remotes, configured));
    }

    [Fact]
    public void A_configured_name_that_matches_nothing_leaves_the_automatic_answer()
    {
        string? resolved = RepoDefaultBranch.Resolve(["refs/remotes/origin/main"], [Local("develop")], [Remote("origin", "main")], "retired");

        Assert.Equal("refs/remotes/origin/main", resolved);
    }

    [Fact]
    public void The_choice_reports_a_stale_setting_and_the_branch_used_instead()
    {
        var refs = new RepoRefs([Local("main")], [], [], new RepoHeadInfo("main", Id), "refs/heads/main") { ConfiguredDefaultBranch = "retired" };

        RepoDefaultBranchChoice choice = refs.DefaultBranchChoice;

        Assert.Equal(new RepoDefaultBranchChoice("retired", "refs/heads/main", true), choice);
        Assert.False(choice.IsAuto);
        Assert.Equal("main", choice.EffectiveName);
    }

    [Theory]
    [InlineData("refs/heads/develop", "develop")]
    [InlineData("refs/remotes/origin/main", "main")]
    [InlineData("refs/remotes/origin/release/1.0", "release/1.0")]
    [InlineData("refs/tags/v1", null)]
    [InlineData("refs/remotes/origin", null)]
    public void A_full_ref_name_is_cut_down_to_the_branch_name(string full, string? expected)
    {
        Assert.Equal(expected, RepoDefaultBranch.ShortNameOf(full));
    }

    private static LocalBranchInfo Local(string name)
    {
        return new LocalBranchInfo(name, Id, false, null, 0, 0, false, null, When);
    }

    private static RemoteBranchInfo Remote(string remote, string branch)
    {
        return new RemoteBranchInfo($"{remote}/{branch}", remote, Id, When);
    }
}
