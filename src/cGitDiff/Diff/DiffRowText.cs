namespace cGitDiff.Diff;

/// <summary>Makes the text of a diff line safe to put into an editor document, where a stray carriage return or Unicode line break would split the line and shift every row below it.</summary>
public static class DiffRowText
{
    private const char CarriageReturnMark = '␍';
    private const char LineBreakMark = '␤';
    private const char CarriageReturn = '\r';
    private const char LineFeed = '\n';
    private const char NextLine = '\u0085';
    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    public static string Safe(string text)
    {
        if (text.AsSpan().IndexOfAny(CarriageReturn, LineFeed, NextLine) < 0 && text.AsSpan().IndexOfAny(LineSeparator, ParagraphSeparator) < 0)
        {
            return text;
        }

        return string.Create(text.Length, text, static (span, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                span[i] = Map(source[i]);
            }
        });
    }

    private static char Map(char c)
    {
        return c switch
        {
            CarriageReturn => CarriageReturnMark,
            LineFeed or NextLine or LineSeparator or ParagraphSeparator => LineBreakMark,
            _ => c,
        };
    }
}
