using System.Windows.Media;
using cGitDiff.History;

namespace cGitDiff.Tests.History;

/// <summary>A palette of literal colours, so the renderer runs in tests without the app's resources.</summary>
public static class HistoryGlobalTestPalette
{
    public static HistoryGlobalPalette Create()
    {
        return new HistoryGlobalPalette(new HistoryGlobalBrushes
        {
            Default = Solid(Colors.MediumPurple),
            Current = Solid(Colors.DodgerBlue),
            Other = Solid(Colors.Gray),
            Stash = Solid(Colors.DimGray),
            Lost = Solid(Colors.DarkGray),
            Uncommitted = Solid(Colors.DodgerBlue),
            SearchHit = Solid(Colors.Orange),
            BisectRange = Solid(Colors.Goldenrod),
            NodeFill = Solid(Colors.White),
            PillAccent = Solid(Colors.DodgerBlue),
            PillSoftAccent = Solid(Colors.LightSkyBlue),
            PillNeutral = Solid(Colors.LightGray),
            PillStroke = Solid(Colors.Silver),
            PillWarningFill = Solid(Colors.LemonChiffon),
            PillWarningText = Solid(Colors.DarkGoldenrod),
            TextOnAccent = Solid(Colors.White),
            PillAccentText = Solid(Colors.RoyalBlue),
            PillStashFill = Solid(Colors.Gainsboro),
            PillUncommittedFill = Solid(Colors.White),
            TextSecondary = Solid(Colors.DimGray),
            Selection = Solid(Colors.Black),
            Comparison = Solid(Colors.DodgerBlue),
            BisectGoodFill = Solid(Colors.Honeydew),
            BisectGoodText = Solid(Colors.Green),
            BisectBadFill = Solid(Colors.MistyRose),
            BisectBadText = Solid(Colors.Firebrick),
            BisectTestingFill = Solid(Colors.LemonChiffon),
            BisectTestingText = Solid(Colors.DarkGoldenrod),
            BisectSkippedFill = Solid(Colors.Gainsboro),
            BisectSkippedText = Solid(Colors.DimGray),
        });
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
