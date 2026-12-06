using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Dialogs;

namespace cGitDiff.Worktree;

/// <summary>The one-box dialogs of the worktree menu, such as Lock and Move: an optional intro, a labelled text box and an optional hint.</summary>
public sealed partial class WorktreeTextDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private readonly Func<string, string?> validate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string text;

    public WorktreeTextDialogViewModel(string? intro, string label, string placeholder, string? hint, string initialText, bool usesCodeFont, Func<string, string?> validate)
    {
        Intro = intro;
        Label = label;
        Placeholder = placeholder;
        Hint = hint;
        UsesCodeFont = usesCodeFont;
        this.validate = validate;
        text = initialText;
    }

    public string? Intro { get; }

    public string Label { get; }

    public string Placeholder { get; }

    public string? Hint { get; }

    /// <summary>True for a path, which the demo shows in the monospaced font.</summary>
    public bool UsesCodeFont { get; }

    public bool HasIntro => Intro is not null;

    public bool HasHint => Hint is not null;

    public string? Error => validate(Text);

    public bool CanConfirm => Error is null;
}
