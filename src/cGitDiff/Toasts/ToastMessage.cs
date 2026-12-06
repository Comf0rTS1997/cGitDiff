using System.Windows.Input;
using cGitDiff.RichText;

namespace cGitDiff.Toasts;

/// <summary>What a toast shows: the text, and the button when the toast has an action.</summary>
public sealed class ToastMessage
{
    public ToastMessage(RichTextLine rich, string? actionLabel, ICommand? actionCommand)
    {
        Rich = rich;
        ActionLabel = actionLabel;
        ActionCommand = actionCommand;
    }

    public RichTextLine Rich { get; }

    public string Text => Rich.ToPlain();

    public string? ActionLabel { get; }

    public ICommand? ActionCommand { get; }

    public bool HasAction => ActionCommand is not null;
}
