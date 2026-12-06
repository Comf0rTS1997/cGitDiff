using System.Windows.Input;
using Wpf.Ui.Controls;
using cGitDiff.RichText;

namespace cGitDiff.Shell;

/// <summary>How serious a state bar entry is.</summary>
public enum ShellStateBarSeverity
{
    Informational,
    Success,
    Warning,
    Error,
}

/// <summary>A button on a state bar entry, such as Continue or Abort.</summary>
public sealed record ShellStateBarAction(string Label, ICommand Command)
{
    /// <summary>Explains the button, and why it is disabled while it is.</summary>
    public string? ToolTip { get; init; }

    /// <summary>The glyph before the label, or null for a text-only button.</summary>
    public SymbolRegular? Icon { get; init; }

    /// <summary>How the button is drawn: plain, accent for the likely next step, subtle for a minor one.</summary>
    public ShellStateBarActionAppearance Appearance { get; init; }

    /// <summary>The button the user most likely wants next, drawn in the accent color; the same as an Accent appearance.</summary>
    public bool IsAccent
    {
        get => Appearance == ShellStateBarActionAppearance.Accent;
        init => Appearance = value ? ShellStateBarActionAppearance.Accent : ShellStateBarActionAppearance.Default;
    }

    public bool HasIcon => Icon is not null;

    /// <summary>The glyph for a binding, which cannot take a missing one; empty when there is no icon.</summary>
    public SymbolRegular IconSymbol => Icon ?? default;
}

/// <summary>One bar under the command bar; Id is stable so the shell can tell a changed bar from a new one.</summary>
public sealed record ShellStateBarEntry(string Id, ShellStateBarSeverity Severity, string Text, IReadOnlyList<ShellStateBarAction> Actions)
{
    private readonly RichTextLine? rich;

    /// <summary>A bar with a styled text; Text then holds its plain form.</summary>
    public ShellStateBarEntry(string id, ShellStateBarSeverity severity, RichTextLine text, IReadOnlyList<ShellStateBarAction> actions)
        : this(id, severity, text.ToPlain(), actions)
    {
        rich = text;
    }

    /// <summary>Entries show in ascending order.</summary>
    public int Order { get; init; }

    /// <summary>The text with its styles; the plain Text as one run when the bar was made from a string.</summary>
    public RichTextLine Rich => rich ?? new RichTextLine(Text);

    /// <summary>The glyph before the text, such as a merge or a rebase; null draws the one the severity brings.</summary>
    public SymbolRegular? Icon { get; init; }

    /// <summary>One of the demo's stroke icons drawn instead of a Fluent glyph, or null.</summary>
    public ShellPathIcon? PathIcon { get; init; }

    public bool HasPathIcon => PathIcon is not null;

    /// <summary>The glyph to draw: the entry's own, else the severity's.</summary>
    public SymbolRegular DisplayIcon => Icon ?? SeverityIcon(Severity);

    private static SymbolRegular SeverityIcon(ShellStateBarSeverity severity)
    {
        return severity switch
        {
            ShellStateBarSeverity.Success => SymbolRegular.CheckmarkCircle24,
            ShellStateBarSeverity.Warning => SymbolRegular.Warning24,
            ShellStateBarSeverity.Error => SymbolRegular.ErrorCircle24,
            _ => SymbolRegular.Info24,
        };
    }
}

/// <summary>Supplies bars for states the user must never miss: a rebase in progress, a detached HEAD, bisect; register it scoped.</summary>
public interface IShellStateBarSource
{
    /// <summary>Raised on the UI thread when Entries changed.</summary>
    event EventHandler? Changed;

    IReadOnlyList<ShellStateBarEntry> Entries { get; }
}
