using System.Text;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoRefParserTests
{
    [Fact]
    public void Real_for_each_ref_output_is_parsed_into_branches_remotes_and_tags()
    {
        RepoRefs refs = ParseCaptured(new RepoHeadInfo("main", GitObjectId.Empty));

        Assert.Equal(["feature/x", "gone-branch", "locked-branch", "main", "other"], refs.Branches.Select(b => b.Name).ToArray());
        Assert.Equal(["origin/feature/x", "origin/main", "origin/other"], refs.RemoteBranches.Select(b => b.Name).ToArray());
        Assert.Equal(["annotated1", "light1"], refs.Tags.Select(t => t.Name).ToArray());
    }

    [Fact]
    public void Branch_details_come_from_their_fields()
    {
        RepoRefs refs = ParseCaptured(new RepoHeadInfo("main", GitObjectId.Empty));

        LocalBranchInfo main = refs.Branches.Single(b => b.Name == "main");
        Assert.True(main.IsCurrent);
        Assert.Equal("origin/main", main.Upstream);
        Assert.Equal(Path.GetFullPath("C:/sample/work"), main.WorktreePath);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1793815841), main.CommitterDate);

        LocalBranchInfo other = refs.Branches.Single(b => b.Name == "other");
        Assert.False(other.IsCurrent);
        Assert.Null(other.Upstream);
        Assert.Null(other.WorktreePath);

        Assert.Equal(Path.GetFullPath("C:/sample/wt-locked"), refs.Branches.Single(b => b.Name == "locked-branch").WorktreePath);
    }

    [Fact]
    public void An_annotated_tag_carries_its_peeled_commit_and_message()
    {
        RepoRefs refs = ParseCaptured(new RepoHeadInfo("main", GitObjectId.Empty));

        TagInfo annotated = refs.Tags.Single(t => t.Name == "annotated1");
        TagInfo light = refs.Tags.Single(t => t.Name == "light1");
        Assert.True(annotated.IsAnnotated);
        Assert.Equal("annotated tag message", annotated.Subject);
        Assert.Equal(light.CommitId, annotated.CommitId);
        Assert.NotEqual(annotated.Id, annotated.CommitId);
        Assert.False(light.IsAnnotated);
    }

    [Fact]
    public void Head_takes_the_commit_of_its_branch()
    {
        RepoRefs refs = ParseCaptured(new RepoHeadInfo("main", GitObjectId.Empty));

        Assert.Equal(refs.Branches.Single(b => b.Name == "main").Id, refs.Head.Id);
        Assert.Equal("refs/heads/main", refs.DefaultBranch);
    }

    [Theory]
    [InlineData("ahead 2", 2, 0, false)]
    [InlineData("behind 3", 0, 3, false)]
    [InlineData("ahead 12, behind 34", 12, 34, false)]
    [InlineData("gone", 0, 0, true)]
    [InlineData("", 0, 0, false)]
    public void Track_text_is_read_for_every_shape_git_prints(string track, int ahead, int behind, bool gone)
    {
        var parser = new RepoRefParser();
        string id = new('a', GitObjectId.Sha1HexLength);
        parser.Add(Encoding.UTF8.GetBytes($"{id}\0refs/heads/x\0\0refs/remotes/origin/x\0origin/x\0{track}\0 \0\01700000000\0\0subject"));

        LocalBranchInfo branch = Assert.Single(parser.Build(new RepoHeadInfo(null, GitObjectId.Empty)).Branches);

        Assert.Equal(ahead, branch.Ahead);
        Assert.Equal(behind, branch.Behind);
        Assert.Equal(gone, branch.UpstreamGone);
    }

    [Fact]
    public void A_record_with_an_unreadable_object_id_is_skipped()
    {
        var parser = new RepoRefParser();

        parser.Add(Encoding.UTF8.GetBytes("not-an-id\0refs/heads/x\0\0\0\0\0 \0\0\0\0s"));

        Assert.Empty(parser.Build(new RepoHeadInfo(null, GitObjectId.Empty)).Branches);
    }

    [Fact]
    public void Origin_HEAD_decides_the_default_branch()
    {
        var parser = new RepoRefParser();
        string id = new('b', GitObjectId.Sha1HexLength);
        parser.Add(Encoding.UTF8.GetBytes($"{id}\0refs/remotes/origin/HEAD\0\0\0\0\0 \0\01700000000\0refs/remotes/origin/develop\0s"));
        parser.Add(Encoding.UTF8.GetBytes($"{id}\0refs/remotes/origin/develop\0\0\0\0\0 \0\01700000000\0\0s"));

        RepoRefs refs = parser.Build(new RepoHeadInfo(null, GitObjectId.Empty));

        Assert.Equal("refs/remotes/origin/develop", refs.DefaultBranch);
        Assert.Equal("origin/develop", Assert.Single(refs.RemoteBranches).Name);
    }

    private static RepoRefs ParseCaptured(RepoHeadInfo head)
    {
        byte[] data = CapturedGitOutput.ReadBytes("for-each-ref-sample.bin");
        var parser = new RepoRefParser();
        ReadOnlySpan<byte> rest = data;

        while (!rest.IsEmpty)
        {
            int end = rest.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];
            parser.Add(line);
        }

        return parser.Build(head);
    }
}
