using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.FileTree;
using cGitDiff.Picker;
using cGitDiff.Toasts;

namespace cGitDiff.Stash;

/// <summary>What the Show changes dialog ends with: the confirm button pops the stash, the Apply button keeps it.</summary>
public enum StashDialogChoice
{
    Pop,
    Apply,
}

/// <summary>The read-only look inside a stash: where it was made, its files and the diff of the selected one.</summary>
public sealed partial class StashChangesDialogViewModel : ObservableObject, IDisposable
{
    private readonly RepoContext repo;
    private readonly GitObjectId stash;
    private readonly IToastService toasts;
    private CancellationTokenSource? loading;

    [ObservableProperty]
    private DiffFileChange? selectedFile;

    [ObservableProperty]
    private object? selectedRow;

    public StashChangesDialogViewModel(RepoContext repo, GitObjectId stash, IReadOnlyList<DiffFileChange> files, DiffViewModel diff, IToastService toasts)
    {
        this.repo = repo;
        this.stash = stash;
        this.toasts = toasts;
        Files = files;
        Diff = diff;
        diff.IsReadOnly = true;
        FileTree = new FileTreeList<DiffFileChange>(file => file.Path);
        FileTree.FolderToggled += OnFolderToggled;
        FileTree.Show(files);
        SelectedFile = FileTree.FirstFile;
    }

    /// <summary>The line above the list: the branch, the commit the stash is based on and when it was made.</summary>
    public string Header { get; init; } = string.Empty;

    public IReadOnlyList<DiffFileChange> Files { get; }

    /// <summary>The files under one row per folder, as the list shows them.</summary>
    public FileTreeList<DiffFileChange> FileTree { get; }

    public DiffViewModel Diff { get; }

    public StashDialogChoice Choice { get; private set; } = StashDialogChoice.Pop;

    public string Summary => Files.Count == 1 ? "1 file" : $"{Files.Count} files";

    /// <summary>Records that the dialog ends with Apply instead of Pop.</summary>
    public void ChooseApply()
    {
        Choice = StashDialogChoice.Apply;
    }

    public void Dispose()
    {
        loading?.Cancel();
        loading?.Dispose();
    }

    partial void OnSelectedFileChanged(DiffFileChange? value)
    {
        SelectedRow = value;
        loading?.Cancel();
        loading?.Dispose();
        loading = null;
        if (value is null)
        {
            Diff.Clear();
            return;
        }

        var source = new CancellationTokenSource();
        loading = source;
        _ = PickerBackgroundWork.RunAsync(() => ShowDiffAsync(value, source.Token), toasts);
    }

    // The list hands over whatever row it selects, and only a file row is a file to show.
    partial void OnSelectedRowChanged(object? value)
    {
        if (value is DiffFileChange file)
        {
            SelectedFile = file;
        }
    }

    private void OnFolderToggled(object? sender, EventArgs e)
    {
        if (SelectedFile is { } file && FileTree.Shows(file))
        {
            SelectedRow = file;
        }
    }

    private Task ShowDiffAsync(DiffFileChange file, CancellationToken cancellationToken)
    {
        return Diff.LoadAsync(new DiffLocation(repo, new DiffTarget.StashCommit(stash), file.Path, file.OldPath), cancellationToken);
    }
}
