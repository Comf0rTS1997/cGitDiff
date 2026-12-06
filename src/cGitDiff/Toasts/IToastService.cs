using cGitDiff.RichText;
using Wpf.Ui.Controls;

namespace cGitDiff.Toasts;

/// <summary>Short, transient messages shown over the window of the scope that owns the service.</summary>
public interface IToastService
{
    /// <summary>Gives the service the presenter of its window; toasts raised earlier are shown then.</summary>
    void AttachHost(SnackbarPresenter presenter);

    /// <summary>Shows a message whose runs may be bold or in the code font; safe to call from any thread.</summary>
    void Show(ToastKind kind, RichTextLine text);

    /// <summary>Shows a message with one action button that closes the toast when it runs, from any thread.</summary>
    void Show(ToastKind kind, RichTextLine text, ToastAction action);
}
