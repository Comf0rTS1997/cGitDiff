namespace cGitDiff.Core.History;

/// <summary>Measures label text in world units at 100 % zoom; the canvas supplies real font metrics.</summary>
public interface IHistoryGlobalTextMeasurer
{
    double Measure(string text);
}

/// <summary>A character-count estimate for tests and for hosts that have no font at hand.</summary>
public sealed class HistoryGlobalEstimatedTextMeasurer : IHistoryGlobalTextMeasurer
{
    public double Measure(string text)
    {
        return text.Length * HistoryGlobalMetrics.EstimatedCharWidth;
    }
}
