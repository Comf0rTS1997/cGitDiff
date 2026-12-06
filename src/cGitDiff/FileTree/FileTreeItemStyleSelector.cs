using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.FileTree;

/// <summary>Gives the folder rows of a list their own container style, which the list cannot focus or select, and every other row its usual style.</summary>
/// <remarks>A list using it needs Standard virtualization, since a recycled container keeps the style this gave its previous row.</remarks>
public sealed class FileTreeItemStyleSelector : StyleSelector
{
    public Style? FolderStyle { get; set; }

    /// <summary>The style of every other row; null keeps the list's implicit row style.</summary>
    public Style? RowStyle { get; set; }

    public override Style? SelectStyle(object item, DependencyObject container)
    {
        if (item is not FileTreeFolderRow)
        {
            return RowStyle;
        }

        return FolderStyle ?? throw new InvalidOperationException("A file tree list needs a folder row style.");
    }
}
