using cGitDiff.Conflict;
using cGitDiff.Core.Conflict;

namespace cGitDiff.Tests.Conflict;

public sealed class ConflictResolutionModelTests
{
    private const string Text = "a\n<<<<<<< HEAD\n1\n=======\n2\n>>>>>>> x\nb\n";

    [Fact]
    public void A_new_model_shows_the_markers_and_has_no_resolved_chunk()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse(Text));

        Assert.Equal(Text, model.ResultText);
        Assert.True(model.HasMarkers);
        Assert.Equal(0, model.ResolvedCount);
        Assert.False(model.IsEdited);
        Assert.Single(model.ResultPane.ChunkRanges);
    }

    [Fact]
    public void Picking_every_chunk_clears_the_markers()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse(Text));

        Assert.True(model.Pick(0, ConflictResolution.Theirs));

        Assert.Equal("a\n2\nb\n", model.ResultText);
        Assert.False(model.HasMarkers);
        Assert.Equal(1, model.ResolvedCount);
    }

    [Fact]
    public void A_hand_edit_blocks_chunk_picks_and_drops_the_chunk_ranges()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse(Text));

        model.SetEditedText("changed\n");

        Assert.True(model.IsEdited);
        Assert.False(model.Pick(0, ConflictResolution.Ours));
        Assert.Empty(model.ResultPane.ChunkRanges);
        Assert.Equal("changed\n", model.ResultText);
    }

    [Fact]
    public void Typing_the_generated_text_back_is_not_an_edit()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse(Text));
        model.Pick(0, ConflictResolution.Ours);

        model.SetEditedText("a\n1\nb\n");

        Assert.False(model.IsEdited);
    }

    [Fact]
    public void Discarding_the_edits_restores_the_chunk_choices()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse(Text));
        model.Pick(0, ConflictResolution.Ours);
        model.SetEditedText("changed\n");

        model.DiscardEdits();

        Assert.Equal("a\n1\nb\n", model.ResultText);
    }

    [Fact]
    public void Pick_all_applies_to_every_chunk_and_drops_the_edits()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse("<<<<<<< a\n1\n=======\n2\n>>>>>>> b\nmid\n<<<<<<< a\n3\n=======\n4\n>>>>>>> b\n"));
        model.SetEditedText("changed\n");

        model.PickAll(ConflictResolution.Theirs);

        Assert.Equal("2\nmid\n4\n", model.ResultText);
        Assert.False(model.IsEdited);
    }

    [Fact]
    public void A_chunk_index_outside_the_file_is_refused()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse(Text));

        Assert.Throws<ArgumentOutOfRangeException>(() => model.Pick(1, ConflictResolution.Ours));
    }

    [Fact]
    public void A_file_without_markers_has_a_result_equal_to_its_text()
    {
        var model = new ConflictResolutionModel(ConflictDocument.Parse("plain\n"));

        Assert.Equal("plain\n", model.ResultText);
        Assert.False(model.HasMarkers);
        Assert.Equal(0, model.ChunkCount);
    }
}
