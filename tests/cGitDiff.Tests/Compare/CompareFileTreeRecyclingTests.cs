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

/// <summary>The Compare row list keeps each row in the container style its kind needs while scrolling reuses the containers of rows that left the view.</summary>
[Collection(WpfCollection.Name)]
public sealed class CompareFileTreeRecyclingTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 700;
    private const string FolderStyleKey = "FileTreeFolderItemStyle";
    private const string RowStyleKey = "CompareRowItemStyle";

    // Enough folder and file rows to overflow the list by more than its cache, so scrolling hands old containers to new rows.
    private const int FolderCount = 10;
    private const int FilesPerFolder = 2;

    private readonly WpfAppFixture wpf;
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public CompareFileTreeRecyclingTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
        host = new BlameAppHost(repo);
        repo.CommitFile("shared.txt", "base\n", "base");
        repo.CheckoutNew("feature");

        for (int folder = 0; folder < FolderCount; folder++)
        {
            for (int file = 0; file < FilesPerFolder; file++)
            {
                repo.Write($"folder{folder}/file{file}.txt", "f\n");
            }
        }

        repo.Commit("feature work");
        repo.Checkout("main");
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task Scrolling_down_and_back_up_keeps_folder_rows_in_the_folder_style_and_every_file_and_commit_row_clickable() => wpf.RunAsync(async () =>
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
            var list = (ListBox)window.FindName("RowsList");
            ScrollViewer viewer = Descendants<ScrollViewer>(list).First();
            Assert.True(viewer.ScrollableHeight > 0, "The rows must overflow the list for scrolling to reuse containers.");
            var misstyled = new List<string>();

            await ScrollToTheEndAsync(window, list, viewer, viewer.LineDown, misstyled);
            await ScrollToTheEndAsync(window, list, viewer, viewer.LineUp, misstyled);

            Assert.Empty(misstyled.Distinct());
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        }
        finally
        {
            window.Close();
        }
    });

    // Checks the realized rows after every line, since a reused container shows its wrong style only until it is reused again.
    private static async Task ScrollToTheEndAsync(Window window, ListBox list, ScrollViewer viewer, Action scrollOneLine, List<string> misstyled)
    {
        double offsetBefore;

        do
        {
            offsetBefore = viewer.VerticalOffset;
            scrollOneLine();
            await LayOutAsync(window);
            misstyled.AddRange(MisstyledRows(list));
        }
        while (viewer.VerticalOffset != offsetBefore);
    }

    private static IEnumerable<string> MisstyledRows(ListBox list)
    {
        var folderStyle = (Style)Application.Current.FindResource(FolderStyleKey);
        var rowStyle = (Style)Application.Current.FindResource(RowStyleKey);

        foreach (ListBoxItem container in Descendants<ListBoxItem>(list))
        {
            string? problem = container.DataContext switch
            {
                FileTreeFolderRow folder when container.Style != folderStyle => $"folder row {folder.Path} lost the folder style",
                CompareFileRow file when !IsClickableRow(container, rowStyle) => $"file row {file.Path} is not a clickable row",
                CompareCommitRow commit when !IsClickableRow(container, rowStyle) => $"commit row {commit.Subject} is not a clickable row",
                _ => null,
            };

            if (problem is not null)
            {
                yield return problem;
            }
        }
    }

    private static bool IsClickableRow(ListBoxItem container, Style rowStyle)
    {
        return container.Style == rowStyle && container.Focusable && container.IsEnabled && container.IsHitTestVisible && container.Padding.Left > 0;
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
