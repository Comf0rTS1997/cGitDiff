using System.IO;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Branch;
using cGitDiff.Core.Worktree;
using cGitDiff.Dialogs;
using cGitDiff.Picker;

namespace cGitDiff.Worktree;

/// <summary>The choices of the Add worktree dialog; the dialog confirms only while the folder and the branch choice are usable.</summary>
public sealed partial class WorktreeAddDialogViewModel : ObservableObject, IDialogConfirmGate
{
    private const string InvalidFolderCharacters = "[^\\w.-]";
    private const string FolderSeparator = "-";
    private const string DetachedFolderSuffix = "detached";

    private readonly IReadOnlyCollection<string> allBranches;
    private readonly string repoName;
    private readonly string parentFolder;
    private bool folderEdited;
    private bool updatingFolder;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExisting))]
    [NotifyPropertyChangedFor(nameof(IsNew))]
    [NotifyPropertyChangedFor(nameof(IsDetached))]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    [NotifyPropertyChangedFor(nameof(ShowStartSummary))]
    [NotifyPropertyChangedFor(nameof(ShowStartEditor))]
    private WorktreeBranchMode mode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string? selectedBranch;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string newBranchName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string startPoint;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string folder = string.Empty;

    [ObservableProperty]
    private bool lockWorktree;

    [ObservableProperty]
    private string lockReason = string.Empty;

    [ObservableProperty]
    private bool switchToIt = true;

    public WorktreeAddDialogViewModel(
        IReadOnlyList<string> freeBranches,
        IReadOnlyCollection<string> allBranches,
        string repoName,
        string parentFolder,
        WorktreeBranchMode mode,
        string? branch,
        string startPoint)
    {
        FreeBranches = freeBranches;
        this.allBranches = allBranches;
        this.repoName = repoName;
        this.parentFolder = parentFolder;
        this.startPoint = startPoint;
        this.mode = mode == WorktreeBranchMode.Existing && freeBranches.Count == 0 ? WorktreeBranchMode.New : mode;
        selectedBranch = branch is not null && freeBranches.Contains(branch) ? branch : freeBranches.FirstOrDefault();
        UpdateDefaultFolder();
    }

    public IReadOnlyList<string> FreeBranches { get; }

    public bool CanUseExisting => FreeBranches.Count > 0;

    public bool IsExisting
    {
        get => Mode == WorktreeBranchMode.Existing;
        set => PickMode(value, WorktreeBranchMode.Existing);
    }

    public bool IsNew
    {
        get => Mode == WorktreeBranchMode.New;
        set => PickMode(value, WorktreeBranchMode.New);
    }

    public bool IsDetached
    {
        get => Mode == WorktreeBranchMode.Detached;
        set => PickMode(value, WorktreeBranchMode.Detached);
    }

    public bool NeedsStartPoint => Mode != WorktreeBranchMode.Existing;

    /// <summary>The commit the dialog was opened from, shown read-only in place of the start point box; null when the user types the start point.</summary>
    public PickerCommitSummary? StartSummary { get; init; }

    public bool ShowStartSummary => NeedsStartPoint && StartSummary is not null;

    public bool ShowStartEditor => NeedsStartPoint && StartSummary is null;

    /// <summary>The problem to show; an untouched empty branch name is not shown as a problem yet.</summary>
    public string? Error => Mode == WorktreeBranchMode.New && NewBranchName.Length == 0 ? null : Problem();

    public bool CanConfirm => Problem() is null;

    public WorktreeAddRequest ToRequest()
    {
        var branch = Mode switch
        {
            WorktreeBranchMode.Existing => SelectedBranch,
            WorktreeBranchMode.New => NewBranchName,
            _ => null,
        };

        var start = Mode == WorktreeBranchMode.Existing ? null : StartPoint.Trim();
        var reason = LockWorktree && LockReason.Trim().Length > 0 ? LockReason.Trim() : null;
        return new WorktreeAddRequest(Folder.Trim(), Mode, branch, start, LockWorktree, reason);
    }

    partial void OnFolderChanged(string value)
    {
        folderEdited |= !updatingFolder;
    }

    partial void OnModeChanged(WorktreeBranchMode value)
    {
        OnPropertyChanged(nameof(NeedsStartPoint));
        UpdateDefaultFolder();
    }

    partial void OnSelectedBranchChanged(string? value)
    {
        UpdateDefaultFolder();
    }

    partial void OnNewBranchNameChanged(string value)
    {
        UpdateDefaultFolder();
    }

    private static string Slug(string text)
    {
        var last = text.Split('/')[^1];
        return Regex.Replace(last, InvalidFolderCharacters, FolderSeparator);
    }

    private void PickMode(bool selected, WorktreeBranchMode value)
    {
        if (selected)
        {
            Mode = value;
        }
    }

    private void UpdateDefaultFolder()
    {
        if (folderEdited)
        {
            return;
        }

        var label = Mode switch
        {
            WorktreeBranchMode.Existing => SelectedBranch ?? DetachedFolderSuffix,
            WorktreeBranchMode.New => NewBranchName.Length > 0 ? NewBranchName : DetachedFolderSuffix,
            _ => DetachedFolderSuffix,
        };

        updatingFolder = true;
        Folder = Path.Combine(parentFolder, $"{repoName}{FolderSeparator}{Slug(label)}");
        updatingFolder = false;
    }

    private string? Problem()
    {
        var folderProblem = FolderProblem();
        if (folderProblem is not null)
        {
            return folderProblem;
        }

        return Mode switch
        {
            WorktreeBranchMode.Existing => SelectedBranch is null ? "Pick a branch." : null,
            WorktreeBranchMode.New => BranchNameRules.Validate(NewBranchName, allBranches) ?? StartPointProblem(),
            _ => StartPointProblem(),
        };
    }

    private string? StartPointProblem()
    {
        return StartPoint.Trim().Length == 0 ? "Enter the commit to start from." : null;
    }

    private string? FolderProblem()
    {
        var path = Folder.Trim();
        if (path.Length == 0 || !Path.IsPathRooted(path))
        {
            return "Enter the full path of the new folder.";
        }

        var occupied = Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any();
        return occupied ? "That folder already exists and is not empty." : null;
    }
}
