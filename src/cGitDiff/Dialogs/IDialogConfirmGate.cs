using System.ComponentModel;

namespace cGitDiff.Dialogs;

/// <summary>Implemented by custom dialog content that enables the confirm button only while it is valid.</summary>
public interface IDialogConfirmGate : INotifyPropertyChanged
{
    bool CanConfirm { get; }
}
