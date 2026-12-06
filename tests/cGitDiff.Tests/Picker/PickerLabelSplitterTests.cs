using cGitDiff.Picker;

namespace cGitDiff.Tests.Pickers;

public sealed class PickerLabelSplitterTests
{
    [Fact]
    public void AShortName_StaysWhole_InTheHead()
    {
        var parts = PickerLabelSplitter.Split("feature/x", PickerItem.NoMatch, 0);

        Assert.Equal("feature/x", Assert.Single(parts.Head).Text);
        Assert.Empty(parts.Tail);
    }

    [Fact]
    public void ALongName_KeepsItsLast18Characters_AsTheTail()
    {
        const string name = "2346-research-and-implement-social-media-integration";

        var parts = PickerLabelSplitter.Split(name, PickerItem.NoMatch, 0);

        var tail = Assert.Single(parts.Tail).Text;
        Assert.Equal(PickerLabelSplitter.TailLength, tail.Length);
        Assert.EndsWith(tail, name, StringComparison.Ordinal);
        Assert.Equal(name, Assert.Single(parts.Head).Text + tail);
    }

    [Fact]
    public void AMatchInsideTheHead_IsMarkedBetweenPlainText()
    {
        var parts = PickerLabelSplitter.Split("feature/blame-view", 8, 5);

        Assert.Equal([("feature/", false), ("blame", true), ("-view", false)], parts.Head.Select(segment => (segment.Text, segment.IsMatch)));
    }

    [Fact]
    public void AMatchAcrossTheCut_IsMarkedInBothHalves()
    {
        const string name = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa-match-here-in-the-end";
        var at = name.IndexOf("match", StringComparison.Ordinal);
        var cut = name.Length - PickerLabelSplitter.TailLength;

        var parts = PickerLabelSplitter.Split(name, cut - 2, 5);

        Assert.Contains(parts.Head, segment => segment.IsMatch && segment.Text.Length == 2);
        Assert.Contains(parts.Tail, segment => segment.IsMatch && segment.Text.Length == 3);
        Assert.True(at < cut);
    }
}
