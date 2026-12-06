using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>Measures and draws the text of the map's pills with glyph runs, which is far cheaper than formatted text and safe to call from the layout thread.</summary>
public sealed class HistoryGlobalGlyphText : IHistoryGlobalTextMeasurer
{
    private const string FontFamilyKey = "FontFamily";
    private const double FallbackEmSize = 11;
    private const string Ellipsis = "…";
    private const double BaselineShare = 0.8;

    private readonly Lock gate = new();
    private readonly Dictionary<char, double> advances = [];
    private readonly FaceTables? textFace;
    private readonly double emSize;

    public HistoryGlobalGlyphText()
        : this(ReadEmSize())
    {
    }

    public HistoryGlobalGlyphText(double emSize)
    {
        this.emSize = emSize;
        textFace = TryFace(ReadFontFamily(), FontWeights.SemiBold);
    }

    public double EmSize => emSize;

    /// <summary>The family name of the face the pill text is drawn with, or null when no face was found.</summary>
    internal string? TextFaceName => textFace?.Face.Win32FamilyNames.Values.FirstOrDefault();

    public double Measure(string text)
    {
        if (textFace is null)
        {
            return text.Length * HistoryGlobalMetrics.EstimatedCharWidth;
        }

        double width = 0;

        foreach (char c in text)
        {
            width += AdvanceOf(c);
        }

        return width;
    }

    /// <summary>Shortens the text with an ellipsis so it fits the width.</summary>
    public string Fit(string text, double maxWidth)
    {
        if (Measure(text) <= maxWidth)
        {
            return text;
        }

        double ellipsis = Measure(Ellipsis);
        double width = 0;
        int length = 0;

        while (length < text.Length && width + AdvanceOf(text[length]) + ellipsis <= maxWidth)
        {
            width += AdvanceOf(text[length]);
            length++;
        }

        return text[..length] + Ellipsis;
    }

    /// <summary>A run for a text with its middle line at the given y, or null when the font has no glyphs.</summary>
    public GlyphRun? CreateText(string text, double x, double middleY, double pixelsPerDip)
    {
        return Create(textFace, text, emSize, new Point(x, middleY + (emSize * (BaselineShare - 0.5))), pixelsPerDip);
    }

    private static double ReadEmSize()
    {
        Application? app = Application.Current;
        return app is not null && app.Dispatcher.CheckAccess() && app.TryFindResource("FontSizeSmall") is double size ? size : FallbackEmSize;
    }

    private static FontFamily ReadFontFamily()
    {
        Application? app = Application.Current;
        return app is not null && app.Dispatcher.CheckAccess() && app.TryFindResource(FontFamilyKey) is FontFamily family ? family : SystemFonts.MessageFontFamily;
    }

    private static FaceTables? TryFace(FontFamily family, FontWeight weight)
    {
        var typeface = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
        return typeface.TryGetGlyphTypeface(out GlyphTypeface? face) ? new FaceTables(face) : null;
    }

    private double AdvanceOf(char c)
    {
        if (textFace is null)
        {
            return HistoryGlobalMetrics.EstimatedCharWidth;
        }

        lock (gate)
        {
            if (advances.TryGetValue(c, out double cached))
            {
                return cached;
            }

            double advance = AdvanceFromFace(textFace, c, emSize);
            advances[c] = advance;
            return advance;
        }
    }

    private static double AdvanceFromFace(FaceTables face, char c, double em)
    {
        return face.Map.TryGetValue(c, out ushort glyph) ? face.Advances[glyph] * em : face.Advances[0] * em;
    }

    private static GlyphRun? Create(FaceTables? face, string text, double em, Point origin, double pixelsPerDip)
    {
        if (face is null || text.Length == 0)
        {
            return null;
        }

        var indices = new ushort[text.Length];
        var widths = new double[text.Length];

        for (int i = 0; i < text.Length; i++)
        {
            bool mapped = face.Map.TryGetValue(text[i], out ushort glyph);
            indices[i] = mapped ? glyph : (ushort)0;
            widths[i] = face.Advances[indices[i]] * em;
        }

        return new GlyphRun(face.Face, 0, false, em, (float)pixelsPerDip, indices, origin, widths, null, text.ToCharArray(), null, null, null, null);
    }

    /// <summary>The character and advance tables of a face, read once so later reads from any thread touch only plain dictionaries.</summary>
    private sealed class FaceTables
    {
        public FaceTables(GlyphTypeface face)
        {
            Face = face;
            Map = new Dictionary<int, ushort>(face.CharacterToGlyphMap);
            Advances = new Dictionary<ushort, double>(face.AdvanceWidths);
        }

        public GlyphTypeface Face { get; }

        public Dictionary<int, ushort> Map { get; }

        public Dictionary<ushort, double> Advances { get; }
    }
}
