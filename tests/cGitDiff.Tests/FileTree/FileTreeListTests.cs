using System.Windows;
using System.Windows.Controls;
using cGitDiff.FileTree;

namespace cGitDiff.Tests.FileTree;

/// <summary>The per-view tree state: the rows it shows, the folders collapsed in memory, and the reset when another file set shows.</summary>
public sealed class FileTreeListTests
{
    private static FileTreeList<string> Shown(params string[] paths)
    {
        var tree = new FileTreeList<string>(path => path);
        tree.Show(paths);
        return tree;
    }

    private static FileTreeFolderRow Folder(FileTreeList<string> tree, string path)
    {
        return tree.Rows.OfType<FileTreeFolderRow>().Single(folder => folder.Path == path);
    }

    [Fact]
    public void The_first_file_is_the_topmost_file_row_and_not_the_first_of_the_input()
    {
        FileTreeList<string> tree = Shown("src/a.cs", "docs/b.md");

        Assert.Equal("docs/b.md", tree.FirstFile);
        Assert.Null(Shown().FirstFile);
    }

    [Fact]
    public void Toggling_a_folder_through_its_row_hides_then_shows_its_files_and_tells_the_owner()
    {
        FileTreeList<string> tree = Shown("src/a.cs", "src/b.cs", "docs/c.md");
        int toggled = 0;
        tree.FolderToggled += (_, _) => toggled++;

        FileTreeFolderRow src = Folder(tree, "src");
        src.ToggleCommand.Execute(src);

        Assert.False(tree.Shows("src/a.cs"));
        Assert.True(tree.Shows("docs/c.md"));
        Assert.False(Folder(tree, "src").IsExpanded);
        Assert.Equal(1, toggled);

        FileTreeFolderRow collapsed = Folder(tree, "src");
        collapsed.ToggleCommand.Execute(collapsed);

        Assert.True(tree.Shows("src/a.cs"));
        Assert.True(Folder(tree, "src").IsExpanded);
        Assert.Equal(2, toggled);
    }

    [Fact]
    public void Another_file_set_expands_every_folder_again()
    {
        FileTreeList<string> tree = Shown("src/a.cs", "docs/c.md");
        FileTreeFolderRow src = Folder(tree, "src");
        src.ToggleCommand.Execute(src);

        tree.Show(["src/z.cs"]);

        Assert.True(Folder(tree, "src").IsExpanded);
        Assert.True(tree.Shows("src/z.cs"));
    }

    [Fact]
    public void Toggling_without_a_folder_changes_nothing()
    {
        FileTreeList<string> tree = Shown("src/a.cs");
        IReadOnlyList<object> before = tree.Rows;

        tree.ToggleFolderCommand.Execute(null);

        Assert.Same(before, tree.Rows);
    }

    [Fact]
    public void The_style_selector_gives_folder_rows_the_folder_style_and_every_other_row_the_row_style()
    {
        var folderStyle = new Style(typeof(ListBoxItem));
        var rowStyle = new Style(typeof(ListBoxItem));
        var selector = new FileTreeItemStyleSelector { FolderStyle = folderStyle, RowStyle = rowStyle };
        FileTreeList<string> tree = Shown("a/b.txt");

        Assert.Same(folderStyle, selector.SelectStyle(tree.Rows[0], new DependencyObject()));
        Assert.Same(rowStyle, selector.SelectStyle(tree.Rows[1], new DependencyObject()));
        Assert.Null(new FileTreeItemStyleSelector { FolderStyle = folderStyle }.SelectStyle(tree.Rows[1], new DependencyObject()));
        Assert.Throws<InvalidOperationException>(() => new FileTreeItemStyleSelector().SelectStyle(tree.Rows[0], new DependencyObject()));
    }
}
