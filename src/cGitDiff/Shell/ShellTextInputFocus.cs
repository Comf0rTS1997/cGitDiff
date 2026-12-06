using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Editing;

namespace cGitDiff.Shell;

/// <summary>Tells whether the keyboard focus sits in a place where typing edits text.</summary>
public static class ShellTextInputFocus
{
    public static bool IsTextInputFocused()
    {
        return IsTextInput(Keyboard.FocusedElement);
    }

    /// <summary>True for a control that takes typing; a read-only text box or editor edits nothing, so the app's own Undo stays available there.</summary>
    public static bool IsTextInput(object? element)
    {
        return element switch
        {
            TextBoxBase box => !box.IsReadOnly,
            PasswordBox => true,
            TextArea area => CanEditAtCaret(area),
            _ => false,
        };
    }

    private static bool CanEditAtCaret(TextArea area)
    {
        return area.Document is not null && area.ReadOnlySectionProvider.CanInsert(area.Caret.Offset);
    }
}
