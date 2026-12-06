namespace cGitDiff.RichText;

/// <summary>The text of a bar as styled runs; a plain string is one plain run.</summary>
public sealed class RichTextLine : IEquatable<RichTextLine>
{
    public RichTextLine(IReadOnlyList<RichTextRun> runs)
    {
        Runs = runs.Where(run => run.Text.Length > 0).ToList();
    }

    public RichTextLine(string plain)
        : this([RichTextRun.Plain(plain)])
    {
    }

    public IReadOnlyList<RichTextRun> Runs { get; }

    public static RichTextLine Of(params RichTextRun[] runs)
    {
        return new RichTextLine(runs);
    }

    /// <summary>The text without its styles, for tests, tooltips and automation names.</summary>
    public string ToPlain()
    {
        return string.Concat(Runs.Select(run => run.Text));
    }

    public override string ToString()
    {
        return ToPlain();
    }

    public bool Equals(RichTextLine? other)
    {
        return other is not null && Runs.SequenceEqual(other.Runs);
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as RichTextLine);
    }

    public override int GetHashCode()
    {
        return Runs.Aggregate(0, (hash, run) => HashCode.Combine(hash, run));
    }
}
