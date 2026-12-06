using System.Windows.Input;
using Wpf.Ui.Controls;

namespace cGitDiff.Palette;

/// <summary>One command in the palette; its gesture is declared here once and the shell binds it, so no feature binds keys itself.</summary>
public sealed record PaletteCommand(string Id, string Title, string Category, ICommand Command, bool IsBisectSafe)
{
    /// <summary>The shortcut, or null when the command has none.</summary>
    public KeyGesture? Gesture { get; init; }

    public SymbolRegular? Icon { get; init; }

    /// <summary>Evaluated each time the palette opens; a command that is not available is hidden.</summary>
    public Func<bool>? IsAvailable { get; init; }

    /// <summary>True for a shortcut that must not fire while a text box has the focus, such as Ctrl+Z.</summary>
    public bool IsSuppressedInTextInput { get; init; }

    public bool CheckAvailable()
    {
        return IsAvailable?.Invoke() ?? true;
    }
}
