using System.Windows.Media;

namespace cGitDiff.Themes;

/// <summary>Wraps a code font so every line of text in it is one fixed row tall, with the glyphs centred in the row.</summary>
public static class ThemeCodeRowFont
{
    /// <summary>A font family that draws like the source but has a line spacing of the row height; a source taller than the row keeps its own height.</summary>
    public static FontFamily Create(FontFamily source, double size, double rowHeight)
    {
        if (string.IsNullOrEmpty(source.Source) || size <= 0 || rowHeight <= 0)
        {
            return source;
        }

        double natural = source.LineSpacing * size;
        double height = Math.Max(rowHeight, natural);
        double baseline = Math.Round(((height - natural) / 2) + (source.Baseline * size));
        var wrapper = new FontFamily { LineSpacing = height / size, Baseline = baseline / size };
        wrapper.FamilyMaps.Add(new FontFamilyMap { Target = source.Source });
        return wrapper;
    }
}
