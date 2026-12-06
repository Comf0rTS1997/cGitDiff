namespace cGitDiff.Core.Diff;

/// <summary>Remembers word diffs of line pairs so scrolling back over a pair costs nothing; use it from one thread, such as the UI thread.</summary>
public sealed class DiffWordDiffCache
{
    private const int Capacity = 2048;

    private readonly Dictionary<(string Old, string New), DiffWordResult> entries = new();

    public int Count => entries.Count;

    public DiffWordResult Get(string oldText, string newText)
    {
        if (entries.TryGetValue((oldText, newText), out DiffWordResult? cached))
        {
            return cached;
        }

        if (entries.Count >= Capacity)
        {
            entries.Clear();
        }

        DiffWordResult result = DiffWordDiff.Compute(oldText, newText);
        entries[(oldText, newText)] = result;
        return result;
    }
}
