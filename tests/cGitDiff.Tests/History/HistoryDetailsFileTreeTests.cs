using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.FileTree;
using cGitDiff.History;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

/// <summary>The files of the details pane as a tree: one folder row per folder, the files under it, folders that collapse, and a selection that never lands on a folder.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryDetailsFileTreeTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;
    private const int ManyFiles = 5_000;
    private const int ManyFolders = 50;
    private const int MostRealizedRows = 120;

    private static readonly string[] Paths = ["src/b.cs", "top.txt", "src/a.cs", "docs/c.md"];

    private readonly WpfAppFixture wpf;

    public HistoryDetailsFileTreeTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_pane_shows_a_row_per_folder_with_its_files_under_it_and_binds_without_errors() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using HistoryTestHost host = await ShownAsync(Paths);
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);
        ListBox files = FilesOf(pane);

        Assert.Equal(["[(root)]", "top.txt", "[docs]", "docs/c.md", "[src]", "src/a.cs", "src/b.cs"], Describe(files.Items.Cast<object>()));
        Assert.All(files.Items.OfType<FileTreeFolderRow>(), folder => AssertFolderContainer(files, folder));
        Assert.All(files.Items.OfType<HistoryFileRow>(), file => Assert.True(ContainerOf(files, file).Focusable));
        Assert.Equal(["M", "a.cs"], TextsOf(ContainerOf(files, FileAt(host, "src/a.cs"))));
        Assert.Contains("src", TextsOf(ContainerOf(files, FolderAt(files, "src"))));
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_topmost_file_is_picked_and_its_diff_shows() => wpf.RunAsync(async () =>
    {
        using HistoryTestHost host = await ShownAsync(Paths);
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);

        await HistoryTestHost.WaitUntilAsync(() => host.Details.Diff.Source is not null);

        Assert.Equal("top.txt", host.Details.SelectedFile?.Path);
        Assert.Same(host.Details.SelectedFile, FilesOf(pane).SelectedItem);
        Assert.Equal("top.txt", host.Details.Diff.Source!.Path);
    });

    [Fact]
    public Task Clicking_a_folder_row_collapses_its_files_keeps_the_picked_file_and_shows_it_again_on_expanding() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using HistoryTestHost host = await ShownAsync(Paths);
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);
        ListBox files = FilesOf(pane);
        HistoryFileRow picked = FileAt(host, "src/a.cs");
        files.SelectedItem = picked;
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Diff.Source?.Path == "src/a.cs");

        await ClickAsync(pane, files, "src");

        Assert.Equal(["[(root)]", "top.txt", "[docs]", "docs/c.md", "[src]"], Describe(files.Items.Cast<object>()));
        Assert.False(FolderAt(files, "src").IsExpanded);
        Assert.Null(files.SelectedItem);
        Assert.Same(picked, host.Details.SelectedFile);
        Assert.Equal("src/a.cs", host.Details.Diff.Source!.Path);

        await ClickAsync(pane, files, "src");

        Assert.Equal(7, files.Items.Count);
        Assert.Same(picked, files.SelectedItem);
        Assert.Same(picked, host.Details.SelectedFile);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task A_folder_row_the_list_selects_never_becomes_the_selected_file_and_a_file_row_still_drives_the_diff() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using HistoryTestHost host = await ShownAsync(Paths);
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);
        ListBox files = FilesOf(pane);
        HistoryFileRow first = host.Details.SelectedFile!;

        files.SelectedItem = FolderAt(files, "docs");
        await LayOutAsync(pane);

        Assert.IsType<FileTreeFolderRow>(host.Details.SelectedRow);
        Assert.Same(first, host.Details.SelectedFile);

        files.SelectedItem = FileAt(host, "docs/c.md");
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Diff.Source?.Path == "docs/c.md");

        Assert.Equal("docs/c.md", host.Details.SelectedFile?.Path);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task A_right_click_selects_a_file_row_but_never_a_folder_row() => wpf.RunAsync(async () =>
    {
        using HistoryTestHost host = await ShownAsync(Paths);
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);
        ListBox files = FilesOf(pane);
        HistoryFileRow first = host.Details.SelectedFile!;

        RightClick(ContainerOf(files, FolderAt(files, "src")));
        await LayOutAsync(pane);

        Assert.Same(first, files.SelectedItem);

        RightClick(ContainerOf(files, FileAt(host, "src/b.cs")));
        await LayOutAsync(pane);

        Assert.Equal("src/b.cs", host.Details.SelectedFile?.Path);
    });

    [Fact]
    public async Task Another_commit_shows_every_folder_expanded_again()
    {
        using HistoryTestHost host = await ShownAsync(Paths);
        FileTreeFolderRow src = host.Details.FileTree.Rows.OfType<FileTreeFolderRow>().Single(folder => folder.Path == "src");
        src.ToggleCommand.Execute(src);
        Assert.False(host.Details.FileTree.Shows(FileAt(host, "src/a.cs")));

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c5"));

        Assert.All(host.Details.FileTree.Rows.OfType<FileTreeFolderRow>(), folder => Assert.True(folder.IsExpanded));
        Assert.Equal(host.Details.Files.Count + 3, host.Details.FileTree.Rows.Count);
    }

    [Fact]
    public Task A_commit_of_five_thousand_files_realizes_only_the_visible_rows() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using HistoryTestHost host = await ShownAsync([.. Enumerable.Range(0, ManyFiles).Select(i => $"dir{i % ManyFolders}/file{i}.cs")]);
        var pane = new HistoryDetailsPane { DataContext = host.Details };
        await LayOutAsync(pane);

        Assert.Equal(ManyFiles + ManyFolders, FilesOf(pane).Items.Count);
        Assert.InRange(Descendants<ListBoxItem>(FilesOf(pane)).Count(), 1, MostRealizedRows);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    private static async Task<HistoryTestHost> ShownAsync(IEnumerable<string> paths)
    {
        var host = new HistoryTestHost(HistoryTestGraph.Linear(10));

        foreach (string path in paths)
        {
            host.Logs.Files.Add(new DiffFileChange(path, null, DiffFileChangeStatus.Modified, false, null, null, 1, 0));
        }

        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        return host;
    }

    private static ListBox FilesOf(HistoryDetailsPane pane)
    {
        return (ListBox)pane.FindName("FilesList");
    }

    private static HistoryFileRow FileAt(HistoryTestHost host, string path)
    {
        return host.Details.Files.Single(file => file.Path == path);
    }

    private static FileTreeFolderRow FolderAt(ListBox list, string path)
    {
        return list.Items.OfType<FileTreeFolderRow>().Single(folder => folder.Path == path);
    }

    private static ListBoxItem ContainerOf(ListBox list, object row)
    {
        return Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromItem(row));
    }

    private static void AssertFolderContainer(ListBox list, FileTreeFolderRow folder)
    {
        ListBoxItem container = ContainerOf(list, folder);
        Button toggle = Descendants<Button>(container).Single();

        Assert.False(container.Focusable);
        Assert.Same(Application.Current.FindResource("FileTreeFolderItemStyle"), container.Style);
        Assert.False(toggle.Focusable);
        Assert.Same(folder.ToggleCommand, toggle.Command);
        Assert.Same(folder, toggle.CommandParameter);
    }

    // The folder button runs its command on a click, which is the whole of what the mouse does on a folder row.
    private static async Task ClickAsync(FrameworkElement view, ListBox list, string folderPath)
    {
        Button toggle = Descendants<Button>(ContainerOf(list, FolderAt(list, folderPath))).Single();
        toggle.Command.Execute(toggle.CommandParameter);
        await LayOutAsync(view);
    }

    // The tunnelling mouse down is what each element of the route turns into its own right button event, the list's handler included.
    private static void RightClick(ListBoxItem container)
    {
        TextBlock target = Descendants<TextBlock>(container).Last();
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = Mouse.PreviewMouseDownEvent });
    }

    private static string[] Describe(IEnumerable<object> rows)
    {
        return [.. rows.Select(row => row switch
        {
            FileTreeFolderRow folder => "[" + folder.Name + "]",
            HistoryFileRow file => file.Path,
            _ => row.GetType().Name,
        })];
    }

    private static string[] TextsOf(DependencyObject root)
    {
        return [.. Descendants<TextBlock>(root).Select(text => text.Text).Where(text => text.Length > 0)];
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }
}
