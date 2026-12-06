using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>The brushes of the map as set by the theme; the canvas fills it from its dependency properties.</summary>
public sealed record HistoryGlobalBrushes
{
    public Brush? Default { get; init; }

    public Brush? Current { get; init; }

    public Brush? Other { get; init; }

    public Brush? Stash { get; init; }

    public Brush? Lost { get; init; }

    public Brush? Uncommitted { get; init; }

    public Brush? SearchHit { get; init; }

    public Brush? BisectRange { get; init; }

    public Brush? NodeFill { get; init; }

    public Brush? PillAccent { get; init; }

    public Brush? PillSoftAccent { get; init; }

    public Brush? PillNeutral { get; init; }

    public Brush? PillStroke { get; init; }

    public Brush? PillWarningFill { get; init; }

    public Brush? PillWarningText { get; init; }

    public Brush? PillAccentText { get; init; }

    public Brush? PillStashFill { get; init; }

    public Brush? PillUncommittedFill { get; init; }

    public Brush? TextOnAccent { get; init; }

    public Brush? TextSecondary { get; init; }

    public Brush? Selection { get; init; }

    public Brush? Comparison { get; init; }

    public Brush? BisectGoodFill { get; init; }

    public Brush? BisectGoodText { get; init; }

    public Brush? BisectBadFill { get; init; }

    public Brush? BisectBadText { get; init; }

    public Brush? BisectTestingFill { get; init; }

    public Brush? BisectTestingText { get; init; }

    public Brush? BisectSkippedFill { get; init; }

    public Brush? BisectSkippedText { get; init; }
}

/// <summary>Frozen brushes and the variants the renderer needs, built once per theme so no brush is created while drawing.</summary>
public sealed class HistoryGlobalPalette
{
    private const double OtherOpacity = 0.8;
    private const double FadedEdgeOpacity = 0.55;

    private readonly Brush[] nodeBrushes;
    private readonly Brush[] edgeBrushes;

    public HistoryGlobalPalette(HistoryGlobalBrushes brushes)
    {
        Brush fallback = Frozen(Brushes.Gray);
        Brush Pick(Brush? brush)
        {
            return brush is null ? fallback : Frozen(brush);
        }

        NodeFill = Pick(brushes.NodeFill);
        SearchHit = Pick(brushes.SearchHit);
        BisectRange = Pick(brushes.BisectRange);
        PillAccent = Pick(brushes.PillAccent);
        PillSoftAccent = Pick(brushes.PillSoftAccent);
        PillNeutral = Pick(brushes.PillNeutral);
        PillStroke = Pick(brushes.PillStroke);
        PillWarningFill = Pick(brushes.PillWarningFill);
        PillWarningText = Pick(brushes.PillWarningText);
        TextOnAccent = Pick(brushes.TextOnAccent);
        PillAccentText = Pick(brushes.PillAccentText);
        PillStashFill = Pick(brushes.PillStashFill);
        PillUncommittedFill = Pick(brushes.PillUncommittedFill);
        TextSecondary = Pick(brushes.TextSecondary);
        Selection = Pick(brushes.Selection);
        Comparison = Pick(brushes.Comparison);
        BisectGoodFill = Pick(brushes.BisectGoodFill);
        BisectGoodText = Pick(brushes.BisectGoodText);
        BisectBadFill = Pick(brushes.BisectBadFill);
        BisectBadText = Pick(brushes.BisectBadText);
        BisectTestingFill = Pick(brushes.BisectTestingFill);
        BisectTestingText = Pick(brushes.BisectTestingText);
        BisectSkippedFill = Pick(brushes.BisectSkippedFill);
        BisectSkippedText = Pick(brushes.BisectSkippedText);
        nodeBrushes = BuildClassBrushes(brushes, Pick, false);
        edgeBrushes = BuildClassBrushes(brushes, Pick, true);
    }

    public Brush NodeFill { get; }

    public Brush SearchHit { get; }

    public Brush BisectRange { get; }

    public Brush PillAccent { get; }

    public Brush PillSoftAccent { get; }

    public Brush PillNeutral { get; }

    public Brush PillStroke { get; }

    public Brush PillWarningFill { get; }

    public Brush PillWarningText { get; }

    public Brush PillAccentText { get; }

    public Brush PillStashFill { get; }

    public Brush PillUncommittedFill { get; }

    public Brush TextOnAccent { get; }

    public Brush TextSecondary { get; }

    public Brush Selection { get; }

    public Brush Comparison { get; }

    public Brush BisectGoodFill { get; }

    public Brush BisectGoodText { get; }

    public Brush BisectBadFill { get; }

    public Brush BisectBadText { get; }

    public Brush BisectTestingFill { get; }

    public Brush BisectTestingText { get; }

    public Brush BisectSkippedFill { get; }

    public Brush BisectSkippedText { get; }

    public Brush NodeBrush(HistoryGlobalNodeClass nodeClass)
    {
        return nodeBrushes[(int)nodeClass];
    }

    public Brush EdgeBrush(HistoryGlobalNodeClass nodeClass)
    {
        return edgeBrushes[(int)nodeClass];
    }

    private static Brush[] BuildClassBrushes(HistoryGlobalBrushes brushes, Func<Brush?, Brush> pick, bool forEdges)
    {
        Brush[] byClass =
        [
            pick(brushes.Default),
            pick(brushes.Current),
            pick(brushes.Other),
            pick(brushes.Lost),
            pick(brushes.Stash),
            pick(brushes.Uncommitted),
        ];

        if (forEdges)
        {
            byClass[(int)HistoryGlobalNodeClass.Other] = WithOpacity(byClass[(int)HistoryGlobalNodeClass.Other], FadedEdgeOpacity);
            byClass[(int)HistoryGlobalNodeClass.Lost] = WithOpacity(byClass[(int)HistoryGlobalNodeClass.Lost], FadedEdgeOpacity);
        }
        else
        {
            byClass[(int)HistoryGlobalNodeClass.Other] = WithOpacity(byClass[(int)HistoryGlobalNodeClass.Other], OtherOpacity);
        }

        return byClass;
    }

    private static Brush WithOpacity(Brush brush, double opacity)
    {
        Brush clone = brush.CloneCurrentValue();
        clone.Opacity = opacity;
        clone.Freeze();
        return clone;
    }

    private static Brush Frozen(Brush brush)
    {
        if (brush.IsFrozen)
        {
            return brush;
        }

        Brush clone = brush.CloneCurrentValue();
        clone.Freeze();
        return clone;
    }
}
