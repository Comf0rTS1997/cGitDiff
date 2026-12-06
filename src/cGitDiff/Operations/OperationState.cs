using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Git;

namespace cGitDiff.Operations;

/// <summary>What the status bar shows for a running operation: its label, the phase git reported, the percent and a Cancel button.</summary>
public sealed partial class OperationState : ObservableObject
{
    public const int NoPercent = -1;
    public const string CancellingText = "Cancelling…";

    private const string CancelText = "Cancel";

    private readonly RelayCommand cancelCommand;
    private bool isCancelling;

    [ObservableProperty]
    private string phase = string.Empty;

    [ObservableProperty]
    private string? cancelDisabledReason;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    private int percent = NoPercent;

    public OperationState(string label, Action cancel)
    {
        Label = label;
        cancelCommand = new RelayCommand(() => RequestCancel(cancel), () => CanCancel);
    }

    public string Label { get; }

    public ICommand CancelCommand => cancelCommand;

    /// <summary>False while a step runs that cannot be stopped safely, and once a Cancel has been asked.</summary>
    public bool CanCancel => CancelDisabledReason is null && !isCancelling;

    /// <summary>The reason Cancel is off, or Cancel itself; it shows on the disabled button too.</summary>
    public string CancelToolTip => CancelDisabledReason ?? (isCancelling ? CancellingText : CancelText);

    public bool IsIndeterminate => Percent < 0;

    /// <summary>Must be called on the UI thread; the runner's progress object does that.</summary>
    public void Report(GitProgress progress)
    {
        // Once Cancel was asked the bar keeps saying so, whatever git reports while it stops.
        if (!isCancelling)
        {
            Phase = progress.Phase;
        }

        Percent = progress.Percent;
    }

    /// <summary>Turns Cancel off with the reason for a step that cannot be stopped, or back on with null; call on the UI thread.</summary>
    public void SetCancelDisabledReason(string? reason)
    {
        if (isCancelling)
        {
            return;
        }

        CancelDisabledReason = reason;
    }

    partial void OnCancelDisabledReasonChanged(string? value)
    {
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(CancelToolTip));
        cancelCommand.NotifyCanExecuteChanged();
    }

    private void RequestCancel(Action cancel)
    {
        isCancelling = true;
        Phase = CancellingText;
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(CancelToolTip));
        cancelCommand.NotifyCanExecuteChanged();
        cancel();
    }
}
