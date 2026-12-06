using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Dialogs;

namespace cGitDiff.History;

/// <summary>Content of the Create tag dialog: the name, lightweight or annotated, and the message of an annotated tag.</summary>
public sealed partial class HistoryTagDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private static readonly char[] ForbiddenCharacters = [' ', '~', '^', ':', '?', '*', '[', '\\'];

    private readonly IReadOnlySet<string> existingTags;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private bool isAnnotated;

    [ObservableProperty]
    private string message = string.Empty;

    [ObservableProperty]
    private string? error;

    public HistoryTagDialogViewModel(string target, IReadOnlySet<string> existingTags)
    {
        Target = target;
        this.existingTags = existingTags;
    }

    /// <summary>The commit the tag points at, as the dialog tells the user.</summary>
    public string Target { get; }

    public bool CanConfirm => Name.Length > 0 && Error is null && (!IsAnnotated || Message.Trim().Length > 0);

    partial void OnNameChanged(string value)
    {
        Error = Validate(value);
        OnPropertyChanged(nameof(CanConfirm));
    }

    partial void OnIsAnnotatedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanConfirm));
    }

    partial void OnMessageChanged(string value)
    {
        OnPropertyChanged(nameof(CanConfirm));
    }

    private string? Validate(string value)
    {
        if (value.Length == 0)
        {
            return null;
        }

        if (existingTags.Contains(value))
        {
            return "A tag with this name already exists.";
        }

        bool invalid = value.IndexOfAny(ForbiddenCharacters) >= 0
            || value.Any(char.IsControl)
            || value.StartsWith('-')
            || value.StartsWith('/')
            || value.EndsWith('/')
            || value.EndsWith('.')
            || value.EndsWith(".lock", StringComparison.Ordinal)
            || value.Contains("..", StringComparison.Ordinal)
            || value.Contains("@{", StringComparison.Ordinal);

        return invalid ? "This is not a valid tag name." : null;
    }
}
