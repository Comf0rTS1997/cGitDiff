namespace cGitDiff.Toasts;

/// <summary>The one button of a toast, such as Undo or Pop; the toast closes when it runs.</summary>
public sealed record ToastAction(string Label, Action Invoke);
