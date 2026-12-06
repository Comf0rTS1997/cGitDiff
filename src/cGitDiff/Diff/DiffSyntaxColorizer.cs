using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Diff;

/// <summary>AvalonEdit's syntax colouring with the colours swapped for the theme's syntax tokens, so code reads well in light, dark and high contrast.</summary>
public sealed class DiffSyntaxColorizer : HighlightingColorizer
{
    private const string KeywordKey = "SyntaxKeywordBrush";
    private const string TypeKey = "SyntaxTypeBrush";
    private const string StringKey = "SyntaxStringBrush";
    private const string CommentKey = "SyntaxCommentBrush";
    private const string NumberKey = "SyntaxNumberBrush";
    private const string TagKey = "SyntaxTagBrush";
    private const string AttributeKey = "SyntaxAttributeBrush";

    private static readonly (string Needle, string Key)[] NameRules =
    [
        ("comment", CommentKey),
        ("string", StringKey),
        ("char", StringKey),
        ("number", NumberKey),
        ("digit", NumberKey),
        ("attribute", AttributeKey),
        ("tag", TagKey),
        ("type", TypeKey),
        ("keyword", KeywordKey),
        ("modifier", KeywordKey),
        ("visibility", KeywordKey),
        ("namespace", KeywordKey),
        ("preprocessor", KeywordKey),
    ];

    public DiffSyntaxColorizer(IHighlightingDefinition definition)
        : base(definition)
    {
    }

    protected override void ApplyColorToElement(VisualLineElement element, HighlightingColor color)
    {
        string? key = KeyFor(color);

        if (key is not null && Application.Current?.TryFindResource(key) is Brush brush)
        {
            element.TextRunProperties.SetForegroundBrush(brush);
        }

        if (key == CommentKey)
        {
            ItalicizeElement(element);
        }
    }

    // Only the colour tells tokens apart in the demo and comments are italic, so the weight, style and family of the definition are all ignored.
    private static void ItalicizeElement(VisualLineElement element)
    {
        Typeface current = element.TextRunProperties.Typeface;
        element.TextRunProperties.SetTypeface(new Typeface(current.FontFamily, FontStyles.Italic, current.Weight, current.Stretch));
    }

    private static string? KeyFor(HighlightingColor color)
    {
        string name = color.Name ?? string.Empty;

        foreach ((string needle, string key) in NameRules)
        {
            if (name.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }

        return null;
    }
}
