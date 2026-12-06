using cGitDiff.RichText;

namespace cGitDiff.Toasts;

public static class ToastServiceExtensions
{
    /// <summary>Shows a plain-text message.</summary>
    public static void Show(this IToastService toasts, ToastKind kind, string text)
    {
        toasts.Show(kind, new RichTextLine(text));
    }

    /// <summary>Shows a plain-text message with one action button.</summary>
    public static void Show(this IToastService toasts, ToastKind kind, string text, ToastAction action)
    {
        toasts.Show(kind, new RichTextLine(text), action);
    }

    public static void Info(this IToastService toasts, string text)
    {
        toasts.Show(ToastKind.Info, text);
    }

    public static void Success(this IToastService toasts, string text)
    {
        toasts.Show(ToastKind.Success, text);
    }

    public static void Warning(this IToastService toasts, string text)
    {
        toasts.Show(ToastKind.Warning, text);
    }

    public static void Error(this IToastService toasts, string text)
    {
        toasts.Show(ToastKind.Error, text);
    }
}
