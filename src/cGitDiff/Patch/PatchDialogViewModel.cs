using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Patch;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.FileTree;
using cGitDiff.Platform;

namespace cGitDiff.Patch;

/// <summary>The Apply patch dialog: it checks the patch file whenever the file or the target changes and confirms only when it applies.</summary>
public sealed partial class PatchDialogViewModel : ObservableObject, IDialogConfirmGate
{
    public static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(250);

    private const string PickerTitle = "Choose a patch file";
    private const string PickerFilter = "Patch files|*.patch;*.diff;*.mbox|All files|*.*";
    private const string ChooseFileText = "Choose a patch file.";
    private const string CheckingText = "Checking the patch…";
    private const string FitsText = "The patch applies cleanly.";

    private readonly IPatchService patches;
    private readonly IPlatformFileDialogService files;
    private readonly RepoContext repo;
    private readonly TimeSpan typingDelay;
    private CancellationTokenSource? checkSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private string patchFile = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorkingTree))]
    [NotifyPropertyChangedFor(nameof(IsWorkingTreeAndIndex))]
    [NotifyPropertyChangedFor(nameof(IsCommit))]
    private PatchApplyMode mode = PatchApplyMode.WorkingTree;

    [ObservableProperty]
    private IReadOnlyList<PatchPreviewRow> rows = [];

    [ObservableProperty]
    private string statusText = ChooseFileText;

    [ObservableProperty]
    private bool hasProblem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private bool canApply;

    public PatchDialogViewModel(IPatchService patches, IPlatformFileDialogService files, RepoContext repo, TimeSpan typingDelay)
    {
        this.patches = patches;
        this.files = files;
        this.repo = repo;
        this.typingDelay = typingDelay;
        FileTree = new FileTreeList<PatchPreviewRow>(row => row.Path);
    }

    /// <summary>The files of the patch under one row per folder, as the preview shows them.</summary>
    public FileTreeList<PatchPreviewRow> FileTree { get; }

    public bool IsWorkingTree
    {
        get => Mode == PatchApplyMode.WorkingTree;
        set => ChooseMode(value, PatchApplyMode.WorkingTree);
    }

    public bool IsWorkingTreeAndIndex
    {
        get => Mode == PatchApplyMode.WorkingTreeAndIndex;
        set => ChooseMode(value, PatchApplyMode.WorkingTreeAndIndex);
    }

    public bool IsCommit
    {
        get => Mode == PatchApplyMode.Commit;
        set => ChooseMode(value, PatchApplyMode.Commit);
    }

    public bool CanConfirm => CanApply && PatchFile.Trim().Length > 0;

    /// <summary>Waits for the check that is running, so a test can look at the result.</summary>
    public Task CheckTask { get; private set; } = Task.CompletedTask;

    partial void OnPatchFileChanged(string value)
    {
        Recheck();
    }

    partial void OnModeChanged(PatchApplyMode value)
    {
        Recheck();
    }

    partial void OnRowsChanged(IReadOnlyList<PatchPreviewRow> value)
    {
        FileTree.Show(value);
    }

    [RelayCommand]
    private void Browse()
    {
        if (files.PickFileToOpen(PickerTitle, PickerFilter) is { } picked)
        {
            PatchFile = picked;
        }
    }

    private void ChooseMode(bool selected, PatchApplyMode target)
    {
        if (selected)
        {
            Mode = target;
        }
    }

    private void Recheck()
    {
        checkSource?.Cancel();
        checkSource?.Dispose();
        var source = new CancellationTokenSource();
        checkSource = source;
        CanApply = false;

        if (PatchFile.Trim().Length == 0)
        {
            Show(ChooseFileText, false, []);
            CheckTask = Task.CompletedTask;
            return;
        }

        Show(CheckingText, false, []);
        CheckTask = CheckAsync(PatchFile.Trim(), Mode, source.Token);
    }

    private async Task CheckAsync(string path, PatchApplyMode target, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(typingDelay, cancellationToken);
            var result = await patches.CheckAsync(repo, path, target, cancellationToken);
            Apply(result, target);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
    }

    private void Apply(PatchCheckResult result, PatchApplyMode target)
    {
        CanApply = result.CanApply;
        var rowsOfPatch = result.Files.Select(change => new PatchPreviewRow(change)).ToList();

        if (!result.CanApply)
        {
            Show(result.Problem ?? "The patch does not apply.", true, rowsOfPatch);
            return;
        }

        Show(target == PatchApplyMode.Commit ? CommitsText(result.PatchCount) : FitsText, false, rowsOfPatch);
    }

    private static string CommitsText(int patchCount)
    {
        return patchCount == 1 ? "The patch applies cleanly and becomes 1 commit." : $"All {patchCount} patches apply one after another and become {patchCount} commits.";
    }

    private void Show(string text, bool isProblem, IReadOnlyList<PatchPreviewRow> shown)
    {
        StatusText = text;
        HasProblem = isProblem;
        Rows = shown;
    }
}
