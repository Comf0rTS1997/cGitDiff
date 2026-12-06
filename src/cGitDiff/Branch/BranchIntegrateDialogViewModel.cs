using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Merge;
using cGitDiff.Dialogs;

namespace cGitDiff.Branch;

/// <summary>Which way a branch is brought into the current one.</summary>
public enum BranchIntegrateKind
{
    Merge,
    Rebase,
}

/// <summary>The choices of the Merge and Rebase dialogs: the branch to bring in and, for a merge, how to record it.</summary>
public sealed partial class BranchIntegrateDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private const string PreferredDefault = "develop";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string? selectedTarget;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFastForward))]
    [NotifyPropertyChangedFor(nameof(IsNoFastForward))]
    [NotifyPropertyChangedFor(nameof(IsSquash))]
    private MergeMode mode = MergeMode.Ff;

    public BranchIntegrateDialogViewModel(BranchIntegrateKind kind, string? currentBranch, IReadOnlyList<string> targets, string? preselected)
    {
        Kind = kind;
        CurrentBranch = currentBranch ?? "HEAD";
        Targets = targets;
        selectedTarget = ChooseTarget(targets, preselected);
    }

    public BranchIntegrateKind Kind { get; }

    public string CurrentBranch { get; }

    public IReadOnlyList<string> Targets { get; }

    public bool IsMerge => Kind == BranchIntegrateKind.Merge;

    public string Title => IsMerge ? $"Merge into {CurrentBranch}" : $"Rebase {CurrentBranch}";

    public string TargetLabel => IsMerge ? "Branch to merge" : "Rebase onto";

    public string ConfirmText => IsMerge ? "Merge" : "Rebase";

    public bool CanConfirm => SelectedTarget is not null;

    public bool IsFastForward
    {
        get => Mode == MergeMode.Ff;
        set => PickMode(value, MergeMode.Ff);
    }

    public bool IsNoFastForward
    {
        get => Mode == MergeMode.NoFf;
        set => PickMode(value, MergeMode.NoFf);
    }

    public bool IsSquash
    {
        get => Mode == MergeMode.Squash;
        set => PickMode(value, MergeMode.Squash);
    }

    private static string? ChooseTarget(IReadOnlyList<string> targets, string? preselected)
    {
        if (preselected is not null && targets.Contains(preselected))
        {
            return preselected;
        }

        return targets.Contains(PreferredDefault) ? PreferredDefault : targets.FirstOrDefault();
    }

    private void PickMode(bool selected, MergeMode value)
    {
        if (selected)
        {
            Mode = value;
        }
    }
}
