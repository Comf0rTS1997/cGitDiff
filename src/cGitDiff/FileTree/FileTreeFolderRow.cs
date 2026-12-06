using System.Windows.Input;

namespace cGitDiff.FileTree;

/// <summary>One folder row of a file tree, holding the full folder path; clicking it collapses or expands the files under it.</summary>
public sealed class FileTreeFolderRow
{
    private const string RootName = "(root)";

    public FileTreeFolderRow(string path, bool isExpanded, ICommand toggleCommand)
    {
        Path = path;
        Name = path.Length == 0 ? RootName : path;
        IsExpanded = isExpanded;
        ToggleCommand = toggleCommand;
    }

    /// <summary>The folder the files are in, empty for the files at the top of the repository.</summary>
    public string Path { get; }

    public string Name { get; }

    public bool IsExpanded { get; }

    public ICommand ToggleCommand { get; }
}
