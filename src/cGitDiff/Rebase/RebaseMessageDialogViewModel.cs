using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Dialogs;

namespace cGitDiff.Rebase;

/// <summary>A commit message to edit, for the messages that no row of the rebase list holds, such as the joined message of a squash.</summary>
public sealed partial class RebaseMessageDialogViewModel : ObservableObject, IDialogConfirmGate
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string text;

    public RebaseMessageDialogViewModel(string text)
    {
        this.text = text;
    }

    public bool CanConfirm => !string.IsNullOrWhiteSpace(Text);
}
