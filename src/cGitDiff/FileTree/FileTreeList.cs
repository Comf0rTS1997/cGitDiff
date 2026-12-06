using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace cGitDiff.FileTree;

/// <summary>The rows of one view's file tree and the folders the user collapsed in it; showing another file set expands every folder again.</summary>
public sealed partial class FileTreeList<TFile> : ObservableObject
    where TFile : class
{
    private readonly Func<TFile, string> pathOf;
    private readonly HashSet<string> collapsed = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<TFile> files = [];

    [ObservableProperty]
    private IReadOnlyList<object> rows = [];

    public FileTreeList(Func<TFile, string> pathOf)
    {
        this.pathOf = pathOf;
    }

    /// <summary>Raised after a folder collapsed or expanded, so the owner can select its file again once its row shows.</summary>
    public event EventHandler? FolderToggled;

    /// <summary>The topmost file row, or null when no file shows.</summary>
    public TFile? FirstFile => Rows.OfType<TFile>().FirstOrDefault();

    public void Show(IReadOnlyList<TFile> shown)
    {
        files = shown;
        collapsed.Clear();
        Rows = FileTreeBuilder.Build(files, pathOf, collapsed, ToggleFolderCommand);
    }

    /// <summary>True when the file has a row in the list, that is when its folder is expanded.</summary>
    public bool Shows(TFile file)
    {
        return Rows.Any(row => ReferenceEquals(row, file));
    }

    [RelayCommand]
    private void ToggleFolder(FileTreeFolderRow? folder)
    {
        if (folder is null)
        {
            return;
        }

        if (!collapsed.Remove(folder.Path))
        {
            collapsed.Add(folder.Path);
        }

        Rows = FileTreeBuilder.Build(files, pathOf, collapsed, ToggleFolderCommand);
        FolderToggled?.Invoke(this, EventArgs.Empty);
    }
}
