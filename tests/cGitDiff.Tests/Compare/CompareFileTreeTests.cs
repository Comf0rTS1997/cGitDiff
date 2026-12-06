using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Compare;
using cGitDiff.Core.Compare;
using cGitDiff.FileTree;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Blame;
using cGitDiff.Windowing;

namespace cGitDiff.Tests.Compare;

/// <summary>The files group of the Compare window as a tree: folder rows inside that group only, folders that collapse, and a selection that never lands on a folder.</summary>
[Collection(WpfCollection.Name)]
public sealed class CompareFileTreeTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public CompareFileTreeTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
        host = new BlameAppHost(repo);
        repo.CommitFile("shared.txt", "base\n", "base");
        repo.CheckoutNew("feature");
        repo.Write("src/b.cs", "b\n").Write("src/a.cs", "a\n").Write("docs/c.md", "c\n").CommitFile("top.txt", "t\n", "feature work");
        repo.Checkout("main");
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_files_group_shows_a_row_per_folder_with_its_files_under_it_and_binds_without_errors() => Run(async (window, model, list) =>
    {
        object[] rows = [.. model.Rows.Cast<object>()];
        int filesHeader = Array.IndexOf(rows, model.Rows.FilesHeader);

        Assert.Equal(["Files changed (4)", "[(root)]", "top.txt", "[docs]", "docs/c.md", "[src]", "src/a.cs", "src/b.cs"], Describe(rows.Skip(filesHeader)));
        Assert.DoesNotContain(rows.Take(filesHeader), row => row is FileTreeFolderRow);
        Assert.All(rows.OfType<FileTreeFolderRow>(), folder =>
        {
            ListBoxItem container = ContainerOf(list, folder);
            Assert.False(container.Focusable);
            Assert.Same(Application.Current.FindResource("FileTreeFolderItemStyle"), container.Style);
        });
        Assert.All(rows.OfType<CompareFileRow>(), file => Assert.Same(Application.Current.FindResource("CompareRowItemStyle"), ContainerOf(list, file).Style));
        Assert.Equal("top.txt", model.SelectedFile?.Path);
        Assert.Same(model.SelectedFile, list.SelectedItem);
        await Task.CompletedTask;
    });

    [Fact]
    public Task Clicking_a_folder_row_collapses_its_files_keeps_the_picked_file_and_shows_it_again_on_expanding() => Run(async (window, model, list) =>
    {
        CompareFileRow picked = model.Files.Single(file => file.Path == "src/a.cs");
        list.SelectedItem = picked;
        await model.LastDiffLoad;

        await ClickAsync(window, list, "src");

        Assert.DoesNotContain(model.Rows.Cast<object>(), row => row is CompareFileRow { Path: "src/a.cs" or "src/b.cs" });
        Assert.False(FolderAt(model, "src").IsExpanded);
        Assert.Equal("Files changed (4)", model.Rows.FilesHeader.Text);
        Assert.Same(picked, model.SelectedFile);
        Assert.Equal("src/a.cs", model.Diff.Location!.Path);

        await ClickAsync(window, list, "src");

        Assert.Contains(picked, model.Rows.Cast<object>());
        Assert.Same(picked, list.SelectedItem);
        Assert.Same(picked, model.SelectedRow);
    });

    [Fact]
    public Task A_folder_row_the_list_selects_is_neither_a_file_nor_a_commit_and_changes_nothing() => Run(async (window, model, list) =>
    {
        CompareFileRow first = model.SelectedFile!;

        list.SelectedItem = FolderAt(model, "docs");
        await LayOutAsync(window);

        Assert.IsType<FileTreeFolderRow>(model.SelectedRow);
        Assert.Same(first, model.SelectedFile);
        Assert.False(model.IsShowingCommit);

        list.SelectedItem = model.Files.Single(file => file.Path == "docs/c.md");
        await model.LastDiffLoad;

        Assert.Equal("docs/c.md", model.Diff.Location!.Path);
    });

    [Fact]
    public Task Another_comparison_shows_every_folder_expanded_again() => Run(async (window, model, list) =>
    {
        await ClickAsync(window, list, "src");

        await model.SetTwoDotCommand.ExecuteAsync(null);
        await BlameAppHost.SettleAsync(model.Diff);

        Assert.All(model.FileTree.Rows.OfType<FileTreeFolderRow>(), folder => Assert.True(folder.IsExpanded));
        Assert.Contains(model.Rows.Cast<object>(), row => row is CompareFileRow { Path: "src/a.cs" });
    });

    private Task Run(Func<CompareWindow, CompareViewModel, ListBox, Task> body) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        await host.FocusAsync();
        CompareViewModel model = host.CreateCompare();
        var window = new CompareWindow(model, host.Dialogs, host.Toasts, host.Navigator, new WindowingPageAccess());

        try
        {
            await model.StartAsync(host.Context, new CompareSpec("main", "feature", true));
            await model.LastDiffLoad;
            await BlameAppHost.SettleAsync(model.Diff);
            await LayOutAsync(window);
            await body(window, model, (ListBox)window.FindName("RowsList"));
            await BlameAppHost.SettleAsync(model.Diff);
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        }
        finally
        {
            window.Close();
        }
    });

    private static FileTreeFolderRow FolderAt(CompareViewModel model, string path)
    {
        return model.Rows.Cast<object>().OfType<FileTreeFolderRow>().Single(folder => folder.Path == path);
    }

    private static ListBoxItem ContainerOf(ListBox list, object row)
    {
        return Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromItem(row));
    }

    // The folder button runs its command on a click, which is the whole of what the mouse does on a folder row.
    private static async Task ClickAsync(CompareWindow window, ListBox list, string folderPath)
    {
        Button toggle = Descendants<Button>(ContainerOf(list, FolderAt((CompareViewModel)window.DataContext, folderPath))).Single();
        Assert.False(toggle.Focusable);
        toggle.Command.Execute(toggle.CommandParameter);
        await LayOutAsync(window);
    }

    private static string[] Describe(IEnumerable<object> rows)
    {
        return [.. rows.Select(row => row switch
        {
            CompareGroupHeaderRow header => header.Text,
            FileTreeFolderRow folder => "[" + folder.Name + "]",
            CompareFileRow file => file.Path,
            _ => row.GetType().Name,
        })];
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

    private static async Task LayOutAsync(Window window)
    {
        Assert.True(window.ApplyTemplate() || VisualTreeHelper.GetChildrenCount(window) > 0);
        var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        root.Measure(new Size(LayoutWidth, LayoutHeight));
        root.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        root.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        root.UpdateLayout();
    }
}
