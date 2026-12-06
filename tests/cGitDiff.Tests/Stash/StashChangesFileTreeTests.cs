using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.FileTree;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.History;

namespace cGitDiff.Tests.Stash;

/// <summary>The files of the Show changes dialog as a tree: folder rows over their files, folders that collapse, and a selection that never lands on a folder.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashChangesFileTreeTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;

    public StashChangesFileTreeTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_dialog_lists_a_row_per_folder_with_its_files_under_it_and_picks_the_topmost_file() => Run(async (dialog, content, list) =>
    {
        Assert.Equal(["[(root)]", "top.txt", "[src]", "src/a.cs", "src/b.cs"], Describe(list.Items.Cast<object>()));
        Assert.All(list.Items.OfType<FileTreeFolderRow>(), folder => Assert.False(ContainerOf(list, folder).Focusable));
        Assert.Equal("top.txt", dialog.SelectedFile?.Path);
        Assert.Same(dialog.SelectedFile, list.SelectedItem);
        await WaitUntilAsync(() => dialog.Diff.Source?.Path == "top.txt");
    });

    [Fact]
    public Task Clicking_a_folder_row_collapses_it_keeps_the_picked_file_and_a_folder_row_never_becomes_the_file() => Run(async (dialog, content, list) =>
    {
        DiffFileChange picked = dialog.Files.Single(file => file.Path == "src/b.cs");
        list.SelectedItem = picked;
        await WaitUntilAsync(() => dialog.Diff.Source?.Path == "src/b.cs");
        FileTreeFolderRow src = list.Items.OfType<FileTreeFolderRow>().Single(folder => folder.Path == "src");
        Button toggle = Descendants<Button>(ContainerOf(list, src)).Single();

        toggle.Command.Execute(toggle.CommandParameter);
        await LayOutAsync(content);

        Assert.Equal(["[(root)]", "top.txt", "[src]"], Describe(list.Items.Cast<object>()));
        Assert.Same(picked, dialog.SelectedFile);

        list.SelectedItem = list.Items.OfType<FileTreeFolderRow>().Single(folder => folder.Path == "src");
        await LayOutAsync(content);

        Assert.IsType<FileTreeFolderRow>(dialog.SelectedRow);
        Assert.Same(picked, dialog.SelectedFile);
        Assert.Equal("src/b.cs", dialog.Diff.Source!.Path);
    });

    private Task Run(Func<StashChangesDialogViewModel, StashChangesDialogContent, ListBox, Task> body) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        IReadOnlyList<DiffFileChange> files = [Change("src/b.cs"), Change("top.txt"), Change("src/a.cs")];
        var diff = HistoryDiffFactory.Create(host.Diffs, host.Settings.Store, host.Safety, host.Runner, host.Clipboard, host.Launcher);
        using var dialog = new StashChangesDialogViewModel(host.Repo, HistoryTestGraph.IdOf("c1"), files, diff, host.Toasts);
        var content = new StashChangesDialogContent { DataContext = dialog };
        await LayOutAsync(content);

        await body(dialog, content, Descendants<ListBox>(content).Single());

        await WaitUntilAsync(() => !dialog.Diff.IsLoading);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    private static DiffFileChange Change(string path)
    {
        return new DiffFileChange(path, null, DiffFileChangeStatus.Modified, false, null, null, 1, 0);
    }

    private static Task WaitUntilAsync(Func<bool> condition)
    {
        return HistoryTestHost.WaitUntilAsync(condition);
    }

    private static ListBoxItem ContainerOf(ListBox list, object row)
    {
        return Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromItem(row));
    }

    private static string[] Describe(IEnumerable<object> rows)
    {
        return [.. rows.Select(row => row switch
        {
            FileTreeFolderRow folder => "[" + folder.Name + "]",
            DiffFileChange file => file.Path,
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

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }
}
