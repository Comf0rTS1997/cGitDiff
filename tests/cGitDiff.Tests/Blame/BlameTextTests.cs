using System.Text;
using cGitDiff.Core.Blame;
using ICSharpCode.AvalonEdit.Document;

namespace cGitDiff.Tests.Blame;

public sealed class BlameTextTests
{
    private static byte[] Utf16LittleEndian(string text, bool withMark)
    {
        byte[] body = new UnicodeEncoding(false, false).GetBytes(text);
        return withMark ? [0xFF, 0xFE, .. body] : body;
    }

    [Fact]
    public void A_UTF16_file_with_a_byte_order_mark_is_text_not_binary()
    {
        BlameText text = BlameText.FromBytes(Utf16LittleEndian("one\ntwo\n", true), null);

        Assert.False(text.IsBinary);
        Assert.Equal(("one\ntwo\n", 2), (text.Text, text.LineCount));
    }

    [Fact]
    public void A_big_endian_UTF16_mark_and_a_UTF32_mark_are_told_apart()
    {
        byte[] bigEndian = [0xFE, 0xFF, .. new UnicodeEncoding(true, false).GetBytes("ab\n")];
        byte[] utf32 = [0xFF, 0xFE, 0x00, 0x00, .. new UTF32Encoding(false, false).GetBytes("cd\n")];

        Assert.Equal("ab\n", BlameText.FromBytes(bigEndian, null).Text);
        Assert.Equal("cd\n", BlameText.FromBytes(utf32, null).Text);
    }

    [Fact]
    public void A_UTF16_file_without_a_mark_follows_the_name_the_attribute_gives()
    {
        byte[] bytes = Utf16LittleEndian("one\ntwo\n", false);

        BlameText named = BlameText.FromBytes(bytes, "UTF-16LE");

        Assert.False(named.IsBinary);
        Assert.Equal("one\ntwo\n", named.Text);
        Assert.Null(BlameText.TryDecode(bytes));
    }

    [Theory]
    [InlineData("utf-16le")]
    [InlineData("UTF16")]
    [InlineData("ucs-2le")]
    [InlineData("Windows-1252")]
    [InlineData("Shift_JIS")]
    public void The_names_a_working_tree_encoding_attribute_can_hold_resolve(string name)
    {
        Assert.NotNull(BlameEncodings.Resolve(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-such-encoding")]
    public void An_empty_or_unknown_encoding_name_resolves_to_nothing(string? name)
    {
        Assert.Null(BlameEncodings.Resolve(name));
    }

    [Fact]
    public void Without_a_mark_or_a_name_bytes_with_nul_are_binary_and_other_bytes_read_as_UTF8()
    {
        BlameText binary = BlameText.FromBytes(Utf16LittleEndian("abc\n", false), null);
        BlameText latin = BlameText.FromBytes([0x61, 0xE9, 0x0A], null);

        Assert.True(binary.IsBinary);
        Assert.False(latin.IsBinary);
        Assert.Equal(1, latin.LineCount);
    }

    [Fact]
    public void A_UTF8_mark_is_dropped_and_plain_UTF8_needs_no_attribute_lookup()
    {
        byte[] withMark = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("é\n")];

        Assert.Equal("é\n", BlameText.TryDecode(withMark)!.Text);
        Assert.Equal("é\n", BlameText.TryDecode(Encoding.UTF8.GetBytes("é\n"))!.Text);
        Assert.Equal(BlameText.Empty, BlameText.TryDecode([]));
    }

    [Theory]
    [InlineData("a\rb\nc\n")]
    [InlineData("a\r\rb\n")]
    [InlineData("a\r\r\nb\n")]
    [InlineData("only\rcr\rfile")]
    [InlineData("a\r\nb\r\n")]
    [InlineData("tail\r")]
    public void The_editor_sees_exactly_as_many_lines_as_git_blame_counts(string source)
    {
        BlameText text = BlameText.FromBytes(Encoding.UTF8.GetBytes(source), null);

        int editorLines = new TextDocument(text.Text).LineCount;

        Assert.Equal(text.Text.EndsWith('\n') ? text.LineCount + 1 : text.LineCount, editorLines);
    }

    [Fact]
    public void A_lone_carriage_return_is_shown_as_a_symbol_and_a_line_ending_pair_is_kept()
    {
        BlameText text = BlameText.FromBytes(Encoding.UTF8.GetBytes("a\rb\r\nc\n"), null);

        Assert.Equal("a␍b\r\nc\n", text.Text);
        Assert.Equal(2, text.LineCount);
    }
}
