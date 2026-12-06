using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.FileTree;

namespace cGitDiff.Tests.FileTree;

/// <summary>The shared builder: one folder row per directory with its full path, the files under it in path order, and collapsed folders without files.</summary>
public sealed class FileTreeBuilderTests
{
    private const int ManyFiles = 20_000;
    private const int ManyFolders = 100;

    private static readonly ICommand Toggle = new RelayCommand(() => { });

    private static string[] Describe(IReadOnlyList<object> rows)
    {
        return [.. rows.Select(row => row is FileTreeFolderRow folder ? "[" + folder.Name + "]" : (string)row)];
    }

    private static IReadOnlyList<object> Build(IReadOnlySet<string> collapsed, params string[] paths)
    {
        return FileTreeBuilder.Build(paths, path => path, collapsed, Toggle);
    }

    [Fact]
    public void Files_sit_under_one_row_per_folder_holding_the_full_folder_path_with_the_root_first()
    {
        IReadOnlyList<object> rows = Build(new HashSet<string>(), "src/b/two.cs", "top.txt", "src/a/one.cs", "docs/readme.md", "src/main.cs");

        Assert.Equal(
            ["[(root)]", "top.txt", "[docs]", "docs/readme.md", "[src]", "src/main.cs", "[src/a]", "src/a/one.cs", "[src/b]", "src/b/two.cs"],
            Describe(rows));
        Assert.Equal(string.Empty, ((FileTreeFolderRow)rows[0]).Path);
        Assert.Equal("src/a", ((FileTreeFolderRow)rows[6]).Path);
    }

    [Fact]
    public void Folders_and_files_follow_the_path_order_of_the_changes_tree_case_insensitively_with_the_separator_lowest()
    {
        IReadOnlyList<object> rows = Build(new HashSet<string>(), "src-x/c.txt", "Src/B.txt", "src/a.txt", "src/sub/d.txt");

        Assert.Equal(["[src]", "src/a.txt", "Src/B.txt", "[src/sub]", "src/sub/d.txt", "[src-x]", "src-x/c.txt"], Describe(rows));
    }

    [Fact]
    public void A_collapsed_folder_keeps_its_row_and_hides_its_files()
    {
        IReadOnlyList<object> rows = Build(new HashSet<string> { "src" }, "src/a.txt", "src/b.txt", "docs/c.md");

        Assert.Equal(["[docs]", "docs/c.md", "[src]"], Describe(rows));
        Assert.True(((FileTreeFolderRow)rows[0]).IsExpanded);
        Assert.False(((FileTreeFolderRow)rows[2]).IsExpanded);
    }

    [Fact]
    public void The_root_folder_collapses_by_its_empty_path()
    {
        IReadOnlyList<object> rows = Build(new HashSet<string> { string.Empty }, "a.txt", "b/c.txt");

        Assert.Equal(["[(root)]", "[b]", "b/c.txt"], Describe(rows));
    }

    [Fact]
    public void Every_folder_row_carries_the_toggle_command_and_no_list_means_no_rows()
    {
        IReadOnlyList<object> rows = Build(new HashSet<string>(), "a/x.txt", "b/y.txt");

        Assert.All(rows.OfType<FileTreeFolderRow>(), folder => Assert.Same(Toggle, folder.ToggleCommand));
        Assert.Empty(Build(new HashSet<string>()));
    }

    [Fact]
    public void A_file_row_is_the_callers_own_object()
    {
        var files = new[] { new Item("x/a.txt"), new Item("x/b.txt") };

        IReadOnlyList<object> rows = FileTreeBuilder.Build(files, item => item.Path, new HashSet<string>(), Toggle);

        Assert.Same(files[0], rows[1]);
        Assert.Same(files[1], rows[2]);
    }

    [Fact]
    public void Twenty_thousand_files_in_a_hundred_folders_make_one_row_each_plus_one_per_folder()
    {
        string[] paths = [.. Enumerable.Range(0, ManyFiles).Select(i => $"dir{i % ManyFolders}/file{i}.cs")];

        IReadOnlyList<object> rows = Build(new HashSet<string>(), paths);

        Assert.Equal(ManyFiles + ManyFolders, rows.Count);
        Assert.Equal(ManyFolders, rows.OfType<FileTreeFolderRow>().Count());
    }

    private sealed record Item(string Path);
}
