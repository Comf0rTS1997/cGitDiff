using System.Windows;
using cGitDiff.Palette;

namespace cGitDiff.Tests.Palette;

/// <summary>While the card grows, the part of it that shows goes from the search box's outline to the card's own, its corners rounding between the two.</summary>
public sealed class PaletteOutlineTests
{
    private static readonly PaletteOutline Box = new(new Rect(130, 7, 360, 32), 4);
    private static readonly PaletteOutline Card = new(new Rect(0, 0, 620, 379), 8);

    [Fact]
    public void AtTheStart_TheOutlineIsTheBox_AndAtTheEnd_TheWholeCard()
    {
        Assert.Equal(Box, PaletteOutline.Between(Box, Card, 0));
        Assert.Equal(Card, PaletteOutline.Between(Box, Card, 1));
    }

    [Fact]
    public void HalfWay_BothTheWidthAndTheHeightHaveGrownHalfTheirWay()
    {
        Assert.Equal(new PaletteOutline(new Rect(65, 3.5, 490, 205.5), 6), PaletteOutline.Between(Box, Card, 0.5));
    }

    [Fact]
    public void ACurveThatOvershootsBelowZero_NeverTurnsTheOutlineInsideOut()
    {
        var shown = PaletteOutline.Between(Box, Card, -1);

        Assert.Equal(new PaletteOutline(new Rect(260, 14, 100, 0), 0), shown);
    }
}
