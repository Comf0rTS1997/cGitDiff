using cGitDiff.Core.Conflict;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Conflict;

public sealed class ConflictStageParserTests
{
    private const string Sha = "e69de29bb2d1d6434b8b29ae775ad8c2e48c5391";

    [Fact]
    public void Records_of_one_path_merge_into_its_stage_set_in_listing_order()
    {
        string output = $"100644 {Sha} 1\tb.txt\0100644 {Sha} 2\tb.txt\0100644 {Sha} 3\tb.txt\0100644 {Sha} 2\ta dir/a.txt\0";

        var parsed = ConflictStageParser.Parse(output);

        Assert.Equal(["b.txt", "a dir/a.txt"], parsed.Select(pair => pair.Key));
        Assert.Equal(ConflictStages.Base | ConflictStages.Ours | ConflictStages.Theirs, parsed[0].Value.Stages);
        Assert.Equal(ConflictStages.Ours, parsed[1].Value.Stages);
    }

    [Theory]
    [InlineData(ConflictStages.Base | ConflictStages.Ours | ConflictStages.Theirs, StatusConflictKind.BothModified)]
    [InlineData(ConflictStages.Ours | ConflictStages.Theirs, StatusConflictKind.BothAdded)]
    [InlineData(ConflictStages.Base | ConflictStages.Theirs, StatusConflictKind.DeletedByUs)]
    [InlineData(ConflictStages.Base | ConflictStages.Ours, StatusConflictKind.DeletedByThem)]
    [InlineData(ConflictStages.Ours, StatusConflictKind.AddedByUs)]
    [InlineData(ConflictStages.Theirs, StatusConflictKind.AddedByThem)]
    [InlineData(ConflictStages.Base, StatusConflictKind.BothDeleted)]
    [InlineData(ConflictStages.None, StatusConflictKind.None)]
    public void The_stages_a_path_has_name_the_conflict(ConflictStages stages, StatusConflictKind expected)
    {
        Assert.Equal(expected, ConflictStageParser.KindOf(stages));
    }

    [Fact]
    public void A_record_without_a_tab_is_reported_as_bad_output()
    {
        Assert.Throws<InvalidDataException>(() => ConflictStageParser.Parse("garbage\0"));
    }

    [Fact]
    public void No_output_means_no_conflicts()
    {
        Assert.Empty(ConflictStageParser.Parse(string.Empty));
    }

    [Fact]
    public void A_submodule_entry_is_marked_as_a_gitlink_and_keeps_the_commit_of_each_side()
    {
        string ours = new('a', 40);
        string theirs = new('b', 40);
        string output = $"160000 {ours} 2\tsub\0160000 {theirs} 3\tsub\0";

        var info = Assert.Single(ConflictStageParser.Parse(output)).Value;

        Assert.True(info.IsGitlink);
        Assert.Equal(ours, info.OursId);
        Assert.Equal(theirs, info.TheirsId);
        Assert.Null(info.BaseId);
    }
}
