using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Platform;

namespace cGitDiff.Dialogs;

/// <summary>Content of the confirm, danger and error dialogs: a message, an optional item list and optional copyable details.</summary>
public sealed partial class DialogMessageViewModel : ObservableObject
{
    private readonly IPlatformClipboardService clipboard;

    public DialogMessageViewModel(string message, IReadOnlyList<string> items, string? details, IPlatformClipboardService clipboard)
    {
        Message = message;
        Items = items;
        Details = details;
        this.clipboard = clipboard;
    }

    public string Message { get; }

    public IReadOnlyList<string> Items { get; }

    public string? Details { get; }

    public bool HasItems => Items.Count > 0;

    public bool HasDetails => !string.IsNullOrEmpty(Details);

    [RelayCommand(CanExecute = nameof(HasDetails))]
    private void CopyDetails()
    {
        clipboard.SetText(Details ?? string.Empty);
    }
}
