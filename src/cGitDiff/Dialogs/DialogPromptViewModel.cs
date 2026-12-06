using CommunityToolkit.Mvvm.ComponentModel;

namespace cGitDiff.Dialogs;

/// <summary>Content of the text prompt: the label, the text and the validation error under it.</summary>
public sealed partial class DialogPromptViewModel : ObservableObject, IDialogConfirmGate
{
    private readonly Func<string, string?> validate;

    [ObservableProperty]
    private string text;

    [ObservableProperty]
    private string? error;

    public DialogPromptViewModel(string label, string initialText, Func<string, string?> validate)
    {
        Label = label;
        this.validate = validate;
        text = initialText;
    }

    public string Label { get; }

    public bool CanConfirm => validate(Text) is null;

    partial void OnTextChanged(string value)
    {
        Error = validate(value);
        OnPropertyChanged(nameof(CanConfirm));
    }
}
