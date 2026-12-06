namespace cGitDiff.History;

/// <summary>The sizes the graph cell draws with; the values come from HistoryResources.xaml so no number lives in code.</summary>
public sealed class HistoryGraphMetrics
{
    public double LaneWidth { get; init; }

    public double Padding { get; init; }

    public double TrailingPadding { get; init; }

    public double LineThickness { get; init; }

    public double NodeRadius { get; init; }

    public double MergeNodeRadius { get; init; }

    public double HeadRingRadius { get; init; }

    public double HeadRingThickness { get; init; }

    public double HeadDotRadius { get; init; }

    public double OutlineThickness { get; init; }

    public double CutOpacity { get; init; }

    public double CutStubLength { get; init; }
}
