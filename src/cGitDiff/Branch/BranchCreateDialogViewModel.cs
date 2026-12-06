using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Branch;
using cGitDiff.Dialogs;
using cGitDiff.Picker;

namespace cGitDiff.Branch;

/// <summary>The choices of the New branch dialog; the dialog confirms only while the name and start point are usable.</summary>
public sealed partial class BranchCreateDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private readonly IReadOnlyCollection<string> existingNames;
    private readonly IReadOnlyCollection<string> remoteBranchNames;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    [NotifyPropertyChangedFor(nameof(IsRemoteStart))]
    [NotifyPropertyChangedFor(nameof(TrackText))]
    private string startPoint;

    [ObservableProperty]
    private bool checkoutAfter = true;

    [ObservableProperty]
    private bool track;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartSummary))]
    [NotifyPropertyChangedFor(nameof(ShowStartEditor))]
    private bool isEditingStart;

    public BranchCreateDialogViewModel(IReadOnlyCollection<string> existingNames, IReadOnlyCollection<string> remoteBranchNames, string startPoint)
    {
        this.existingNames = existingNames;
        this.remoteBranchNames = remoteBranchNames;
        this.startPoint = startPoint;
    }

    /// <summary>The commit the branch starts from, shown read-only until the user asks to change it; null when it could not be read.</summary>
    public PickerCommitSummary? StartSummary { get; init; }

    public bool ShowStartSummary => StartSummary is not null && !IsEditingStart;

    public bool ShowStartEditor => !ShowStartSummary;

    /// <summary>The problem with the typed name; nothing is shown before the user typed anything.</summary>
    public string? Error => Name.Length == 0 ? null : BranchNameRules.Validate(Name, existingNames);

    public bool CanConfirm => BranchNameRules.Validate(Name, existingNames) is null && StartPoint.Trim().Length > 0;

    /// <summary>True when the start point is a remote branch, where tracking must be asked for explicitly.</summary>
    public bool IsRemoteStart => remoteBranchNames.Contains(StartPoint.Trim(), StringComparer.Ordinal);

    public string TrackText => $"Track {StartPoint.Trim()} (set it as the upstream)";

    [RelayCommand]
    private void EditStart()
    {
        IsEditingStart = true;
    }

    public BranchCreateRequest ToRequest()
    {
        var mode = IsRemoteStart && Track ? BranchTrackMode.Track : BranchTrackMode.None;
        return new BranchCreateRequest(Name, StartPoint.Trim(), mode, CheckoutAfter);
    }
}

/// <summary>What the New branch dialog decided.</summary>
public sealed record BranchCreateRequest(string Name, string StartPoint, BranchTrackMode TrackMode, bool Checkout);
