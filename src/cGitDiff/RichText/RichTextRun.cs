namespace cGitDiff.RichText;

/// <summary>A stretch of a bar text with one style; any text, such as a commit message, is just the text of a run.</summary>
public readonly record struct RichTextRun(string Text, RichTextRunStyle Style)
{
    public bool IsBold => Style.HasFlag(RichTextRunStyle.Bold);

    public bool IsMono => Style.HasFlag(RichTextRunStyle.Mono);

    public static RichTextRun Plain(string text)
    {
        return new RichTextRun(text, RichTextRunStyle.Plain);
    }

    public static RichTextRun Bold(string text)
    {
        return new RichTextRun(text, RichTextRunStyle.Bold);
    }

    public static RichTextRun Mono(string text)
    {
        return new RichTextRun(text, RichTextRunStyle.Mono);
    }

    public static RichTextRun BoldMono(string text)
    {
        return new RichTextRun(text, RichTextRunStyle.Bold | RichTextRunStyle.Mono);
    }
}
