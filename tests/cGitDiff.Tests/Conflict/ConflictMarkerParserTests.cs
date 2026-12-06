using cGitDiff.Core.Conflict;

namespace cGitDiff.Tests.Conflict;

public sealed class ConflictMarkerParserTests
{
    private const string MergeStyle = "top\n<<<<<<< HEAD\nours one\nours two\n=======\ntheirs one\n>>>>>>> feature\nbottom\n";

    private const string Diff3Style = "top\n<<<<<<< HEAD\nours\n||||||| base\noriginal\n=======\ntheirs\n>>>>>>> feature\nbottom\n";

    [Fact]
    public void Merge_style_markers_split_into_common_and_chunk_segments()
    {
        ConflictDocument document = ConflictDocument.Parse(MergeStyle);

        Assert.Equal(3, document.Segments.Count);
        Assert.Equal(["top\n"], Assert.IsType<ConflictCommonSegment>(document.Segments[0]).Lines);
        ConflictChunk chunk = Assert.IsType<ConflictChunk>(document.Segments[1]);
        Assert.Equal(["ours one\n", "ours two\n"], chunk.Ours);
        Assert.Equal(["theirs one\n"], chunk.Theirs);
        Assert.Null(chunk.Base);
        Assert.Equal("HEAD", chunk.OursLabel);
        Assert.Equal("feature", chunk.TheirsLabel);
        Assert.False(document.HasBase);
        Assert.Equal(["bottom\n"], Assert.IsType<ConflictCommonSegment>(document.Segments[2]).Lines);
    }

    [Fact]
    public void Diff3_style_markers_keep_the_common_ancestor()
    {
        ConflictDocument document = ConflictDocument.Parse(Diff3Style);

        ConflictChunk chunk = Assert.Single(document.Chunks);
        Assert.Equal(["ours\n"], chunk.Ours);
        Assert.Equal(["original\n"], chunk.Base);
        Assert.Equal("base", chunk.BaseLabel);
        Assert.Equal(["theirs\n"], chunk.Theirs);
        Assert.True(document.HasBase);
    }

    [Fact]
    public void Unresolved_choices_render_the_original_text_again()
    {
        Assert.Equal(MergeStyle, ConflictDocument.Parse(MergeStyle).Render([ConflictResolution.Unresolved]));
        Assert.Equal(Diff3Style, ConflictDocument.Parse(Diff3Style).Render([ConflictResolution.Unresolved]));
    }

    [Theory]
    [InlineData(ConflictResolution.Ours, "top\nours one\nours two\nbottom\n")]
    [InlineData(ConflictResolution.Theirs, "top\ntheirs one\nbottom\n")]
    [InlineData(ConflictResolution.OursThenTheirs, "top\nours one\nours two\ntheirs one\nbottom\n")]
    [InlineData(ConflictResolution.TheirsThenOurs, "top\ntheirs one\nours one\nours two\nbottom\n")]
    public void Each_resolution_replaces_the_chunk_with_the_chosen_lines(ConflictResolution resolution, string expected)
    {
        Assert.Equal(expected, ConflictDocument.Parse(MergeStyle).Render([resolution]));
    }

    [Fact]
    public void Several_chunks_resolve_independently_and_report_their_line_ranges()
    {
        const string text = "a\n<<<<<<< HEAD\n1\n=======\n2\n>>>>>>> x\nb\n<<<<<<< HEAD\n3\n=======\n>>>>>>> x\nc\n";
        ConflictDocument document = ConflictDocument.Parse(text);

        ConflictPane result = document.BuildResult([ConflictResolution.Theirs, ConflictResolution.Unresolved]);

        Assert.Equal(2, document.ChunkCount);
        Assert.Equal("a\n2\nb\n<<<<<<< HEAD\n3\n=======\n>>>>>>> x\nc\n", result.Text);
        Assert.Equal(new ConflictLineRange(1, 1), result.ChunkRanges[0]);
        Assert.Equal(new ConflictLineRange(3, 4), result.ChunkRanges[1]);
    }

    [Fact]
    public void A_side_pane_shows_a_placeholder_row_for_a_chunk_side_without_lines()
    {
        ConflictDocument document = ConflictDocument.Parse("a\n<<<<<<< HEAD\n3\n=======\n>>>>>>> x\nc\n");

        ConflictPane theirs = document.BuildSidePane(ConflictSide.Theirs);
        ConflictPane ours = document.BuildSidePane(ConflictSide.Ours);

        Assert.Equal($"a\n{ConflictDocument.NoLinesPlaceholder}\nc\n", theirs.Text);
        Assert.Equal(new ConflictLineRange(1, 1), theirs.ChunkRanges[0]);
        Assert.Equal("a\n3\nc\n", ours.Text);
    }

    [Fact]
    public void Crlf_text_keeps_its_line_endings_and_a_missing_final_newline()
    {
        ConflictDocument document = ConflictDocument.Parse("a\r\n<<<<<<< HEAD\r\n1\r\n=======\r\n2\r\n>>>>>>> x\r\nlast");

        Assert.Equal("\r\n", document.LineEnding);
        Assert.False(document.EndsWithNewline);
        Assert.Equal("a\r\n2\r\nlast", document.Render([ConflictResolution.Theirs]));
    }

    [Fact]
    public void A_separator_line_outside_a_chunk_is_ordinary_text()
    {
        ConflictDocument document = ConflictDocument.Parse("Title\n=======\nbody\n");

        Assert.Equal(0, document.ChunkCount);
        Assert.Equal("Title\n=======\nbody\n", document.Render([]));
    }

    [Fact]
    public void Longer_markers_pair_only_with_markers_of_the_same_size()
    {
        const string text = "<<<<<<<<< HEAD\n=======\nours\n=========\ntheirs\n>>>>>>>>> x\n";

        ConflictChunk chunk = Assert.Single(ConflictDocument.Parse(text).Chunks);

        Assert.Equal(["=======\n", "ours\n"], chunk.Ours);
        Assert.Equal(["theirs\n"], chunk.Theirs);
    }

    [Fact]
    public void An_unclosed_chunk_fails_loudly()
    {
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => ConflictDocument.Parse("a\n<<<<<<< HEAD\nours\n=======\ntheirs\n"));

        Assert.Contains("line 2", error.Message);
    }

    [Fact]
    public void A_chunk_closed_before_its_separator_fails_loudly()
    {
        Assert.Throws<InvalidDataException>(() => ConflictDocument.Parse("<<<<<<< HEAD\nours\n>>>>>>> x\n"));
    }

    [Theory]
    [InlineData("plain\n", false)]
    [InlineData(MergeStyle, true)]
    [InlineData("<<<<<<< HEAD\nopen only\n", true)]
    public void Marker_detection_covers_complete_and_broken_blocks(string text, bool expected)
    {
        Assert.Equal(expected, ConflictMarkerParser.ContainsMarkers(text));
    }

    [Fact]
    public void Empty_text_has_no_segments()
    {
        ConflictDocument document = ConflictDocument.Parse(string.Empty);

        Assert.Empty(document.Segments);
        Assert.Equal(string.Empty, document.Render([]));
    }

    [Fact]
    public void The_number_of_choices_must_match_the_number_of_chunks()
    {
        Assert.Throws<ArgumentException>(() => ConflictDocument.Parse(MergeStyle).Render([]));
    }

    [Fact]
    public void Every_line_keeps_its_own_ending_when_a_file_mixes_lf_and_crlf()
    {
        string text = "a\n<<<<<<< HEAD\nours\r\nours2\n=======\ntheirs\n>>>>>>> x\nb\r\n";
        ConflictDocument document = ConflictDocument.Parse(text);

        Assert.Equal("a\nours\r\nours2\nb\r\n", document.Render([ConflictResolution.Ours]));
        Assert.Equal("a\ntheirs\nb\r\n", document.Render([ConflictResolution.Theirs]));
        Assert.Equal("a\nours\r\nours2\ntheirs\nb\r\n", document.Render([ConflictResolution.OursThenTheirs]));
        Assert.Equal(text, document.Render([ConflictResolution.Unresolved]));
    }

    [Fact]
    public void A_lone_carriage_return_stays_inside_its_line_and_counts_as_a_row_of_the_pane()
    {
        ConflictDocument document = ConflictDocument.Parse("l1\nl3\r4\n<<<<<<< HEAD\nx\r1\n=======\ny\n>>>>>>> t\nend\n");

        ConflictPane ours = document.BuildSidePane(ConflictSide.Ours);

        Assert.Equal("l1\nl3\r4\nx\r1\nend\n", ours.Text);
        Assert.Equal("l1\nl3\r4\nx\r1\nend\n", document.Render([ConflictResolution.Ours]));
        Assert.Equal(new ConflictLineRange(3, 2), ours.ChunkRanges[0]);
    }

    [Fact]
    public void An_unresolved_chunk_is_written_back_with_the_marker_size_and_line_ending_it_had()
    {
        string text = "top\r\n<<<<<<<<< HEAD\r\nours\r\n||||||||| base\r\norig\r\n=========\r\ntheirs\r\n>>>>>>>>> feature\r\nbottom\r\n";
        ConflictDocument document = ConflictDocument.Parse(text);

        Assert.Equal(text, document.Render([ConflictResolution.Unresolved]));
        Assert.Equal(9, document.Chunks[0].MarkerSize);
    }

    [Theory]
    [InlineData("keep\ntheirs\n>>>>>>> feature\n", true)]
    [InlineData("keep\n||||||| base\nmore\n", true)]
    [InlineData("<<<<<<< HEAD\nopen only\n", true)]
    [InlineData("Title\n=======\nbody\n", false)]
    [InlineData("a line with >>>>>>> in the middle\n", false)]
    public void Stray_open_base_and_closing_markers_count_as_markers_but_a_bare_separator_does_not(string text, bool expected)
    {
        Assert.Equal(expected, ConflictMarkerParser.ContainsMarkers(text));
    }
}
