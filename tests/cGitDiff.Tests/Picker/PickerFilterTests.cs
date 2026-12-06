using cGitDiff.Picker;

namespace cGitDiff.Tests.Pickers;

public sealed class PickerFilterTests
{
    private static PickerRow Row(string label)
    {
        return new PickerRow(label, label);
    }

    [Fact]
    public void AnEmptyFilter_KeepsEveryRowInOrder_WithoutHighlights()
    {
        var rows = new[] { Row("main"), Row("develop") };

        var items = PickerFilter.Apply(rows, "   ");

        Assert.Equal(["main", "develop"], items.Select(item => item.Row.Label));
        Assert.All(items, item => Assert.Equal(PickerItem.NoMatch, item.MatchStart));
    }

    [Fact]
    public void ASubstring_MatchesIgnoringCase_AndRemembersTheSpan()
    {
        var rows = new[] { Row("feature/Blame-view"), Row("develop") };

        var items = PickerFilter.Apply(rows, "BLAME");

        var item = Assert.Single(items);
        Assert.Equal(8, item.MatchStart);
        Assert.Equal(5, item.MatchLength);
    }

    [Fact]
    public void ExtraFindText_AlsoMatches_ButHighlightsNothingInTheLabel()
    {
        var rows = new[] { new PickerRow("a", "main worktree") { FindText = "cGitDiff feature/blame" }, Row("other") };

        var items = PickerFilter.Apply(rows, "blame");

        var item = Assert.Single(items);
        Assert.Equal("main worktree", item.Row.Label);
        Assert.Equal(PickerItem.NoMatch, item.MatchStart);
    }

    [Fact]
    public void NothingMatches_GivesAnEmptyList()
    {
        Assert.Empty(PickerFilter.Apply([Row("main")], "zzz"));
    }

    [Fact]
    public void WithAnEmptyFilter_TheCurrentRowStartsSelected()
    {
        var items = PickerFilter.Apply([Row("a"), new PickerRow("b", "b") { IsCurrent = true }, Row("c")], string.Empty);

        Assert.Equal("b", PickerFilter.ChooseSelection(items, string.Empty, null)!.Row.Id);
    }

    [Fact]
    public void WithATypedFilter_TheFirstMatchStartsSelected_EvenWhenTheCurrentRowMatches()
    {
        var items = PickerFilter.Apply([Row("feature/a"), new PickerRow("feature/b", "feature/b") { IsCurrent = true }], "feature");

        Assert.Equal("feature/a", PickerFilter.ChooseSelection(items, "feature", null)!.Row.Id);
    }

    [Fact]
    public void AKeptId_WinsWhenItIsStillListed_AndFallsBackWhenItIsGone()
    {
        var items = PickerFilter.Apply([Row("a"), Row("b")], string.Empty);

        Assert.Equal("b", PickerFilter.ChooseSelection(items, string.Empty, "b")!.Row.Id);
        Assert.Equal("a", PickerFilter.ChooseSelection(items, string.Empty, "gone")!.Row.Id);
    }

    [Fact]
    public void NoItems_SelectNothing()
    {
        Assert.Null(PickerFilter.ChooseSelection([], string.Empty, "a"));
    }
}
