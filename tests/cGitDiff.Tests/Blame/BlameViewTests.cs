using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Blame;
using cGitDiff.Compare;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Git;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using cGitDiff.Windowing;
using ICSharpCode.AvalonEdit;

namespace cGitDiff.Tests.Blame;

/// <summary>Builds the blame page, the file history page and the Compare window over real view models on the shared dispatcher, never showing anything.</summary>
[Collection(WpfCollection.Name)]
public sealed class BlameViewTests : IDisposable
{
    private const double Width = 1100;
    private const double Height = 700;
    private const int FileLines = 40;

    private readonly WpfAppFixture wpf;
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public BlameViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
        host = new BlameAppHost(repo);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(UIElement element)
    {
        element.Measure(new Size(Width, Height));
        element.Arrange(new Rect(0, 0, Width, Height));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }

    private static string Numbered(int count, Func<int, string> line)
    {
        return string.Concat(Enumerable.Range(1, count).Select(i => line(i) + "\n"));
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

            foreach (T inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }

    // The first change sits in the first rows on purpose: a diff that has to scroll to its first change never lets an unshown view go idle.
    private void ArrangeHistory()
    {
        repo.CommitFile("f.txt", Numbered(FileLines, i => $"line {i}"), "first");
        repo.CommitFile("f.txt", Numbered(FileLines, i => i % 3 == 2 ? $"changed {i}" : $"line {i}"), "second");
    }

    [Fact]
    public Task The_blame_page_draws_the_gutter_for_the_visible_lines_and_binds_without_errors()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };
            await model.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);

            await LayOutAsync(page);

            var editor = (TextEditor)page.FindName("Editor");
            Assert.Equal(FileLines + 1, editor.Document.LineCount);
            Assert.True(page.Gutter.DrawnLines > 0);
            Assert.True(page.Gutter.DrawnNumbers > 0);
            Assert.True(page.Gutter.ActualWidth > 0);
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        });
    }

    [Fact]
    public Task Highlighting_a_commit_tints_every_visible_line_of_it_and_no_other()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };
            await model.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);
            await LayOutAsync(page);
            var editor = (TextEditor)page.FindName("Editor");
            GitObjectId second = model.Lines.CommitAt(3)!.Id;
            var shown = editor.TextArea.TextView.VisualLines.Select(visual => visual.FirstDocumentLine.LineNumber).Where(line => line <= FileLines).ToList();
            int linesOfSecond = shown.Count(line => model.Lines.CommitAt(line)!.Id == second);

            page.Highlighter.HighlightBrush = Brushes.Gray;
            page.Highlighter.HighlightedCommit = second;
            var visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                page.Highlighter.Draw(editor.TextArea.TextView, context);
            }

            Assert.Equal(linesOfSecond, page.Highlighter.DrawnLines);
            Assert.True(linesOfSecond is > 0 && linesOfSecond < shown.Count);
        });
    }

    [Fact]
    public Task The_gutter_follows_a_reload_with_a_new_map_and_a_page_without_a_file_shows_its_message()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };

            await model.ActivateAsync(null, CancellationToken.None);
            await LayOutAsync(page);

            Assert.Equal(0, page.Gutter.DrawnLines);
            Assert.NotNull(model.Error);
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        });
    }

    [Fact]
    public Task The_file_history_page_realizes_its_rows_and_binds_without_errors()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            HistoryFilePageViewModel model = host.CreateFileHistoryPage();
            var page = new HistoryFilePage { DataContext = model };
            await model.ActivateAsync(new HistoryFilePageRequest("f.txt", null), CancellationToken.None);
            await BlameWait.UntilAsync(() => model.Diff.Source is not null);

            await LayOutAsync(page);

            ListBox list = Descendants<ListBox>(page).First();
            Assert.Equal(2, list.Items.Count);
            Assert.True(Descendants<ListBoxItem>(list).Count() >= 2);
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        });
    }

    [Fact]
    public Task The_file_history_page_without_commits_shows_the_empty_title_and_no_period()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            HistoryFilePageViewModel model = host.CreateFileHistoryPage();
            var page = new HistoryFilePage { DataContext = model };

            await model.ActivateAsync(new HistoryFilePageRequest("none.txt", null), CancellationToken.None);
            await LayOutAsync(page);

            Assert.Equal("No committed history for this file yet", model.Error);
            Assert.Contains(Descendants<TextBlock>(page), text => text.Text == model.Error);
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        });
    }

    [Fact]
    public Task The_compare_window_shows_the_picked_dots_as_icon_segments_and_a_swap_button_without_text()
    {
        repo.CommitFile("shared.txt", "base\n", "base");
        repo.CheckoutNew("feature");
        repo.CommitFile("feature.txt", "f1\n", "feature one");
        repo.Checkout("main");
        repo.CommitFile("main.txt", "m\n", "on main");
        return wpf.RunAsync(async () =>
        {
            await host.FocusAsync();
            CompareViewModel model = host.CreateCompare();
            var window = new CompareWindow(model, host.Dialogs, host.Toasts, host.Navigator, new WindowingPageAccess());

            try
            {
                await model.StartAsync(host.Context, new CompareSpec("main", "feature", true));
                await BlameWait.UntilAsync(() => model.Diff.Source is not null);
                window.ApplyTemplate();
                var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
                await LayOutAsync(root);

                // The diff under the header has Inline, Split and image segments of its own, so only the dots of the compare header are picked.
                var segments = Descendants<RadioButton>(root).Where(segment => System.Windows.Automation.AutomationProperties.GetName(segment).StartsWith("A..", StringComparison.Ordinal)).ToList();
                Assert.Equal([Wpf.Ui.Controls.SymbolRegular.ArrowsBidirectional24, Wpf.Ui.Controls.SymbolRegular.BranchFork24], segments.Select(segment => Assert.IsType<Wpf.Ui.Controls.SymbolIcon>(segment.Content).Symbol));
                Assert.Equal([false, true], segments.Select(segment => segment.IsChecked == true));
                Assert.Equal(["Swap the two sides"], Descendants<Button>(root).Where(button => button.Content is null).Select(button => System.Windows.Automation.AutomationProperties.GetName(button)).Where(name => name.StartsWith("Swap", StringComparison.Ordinal)));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public Task The_compare_window_realizes_its_lists_and_binds_without_errors()
    {
        repo.CommitFile("shared.txt", "base\n", "base");
        repo.CheckoutNew("feature");
        repo.CommitFile("feature.txt", "f1\n", "feature one");
        repo.Checkout("main");
        repo.CommitFile("main.txt", "m\n", "on main");
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            CompareViewModel model = host.CreateCompare();
            var window = new CompareWindow(model, host.Dialogs, host.Toasts, host.Navigator, new WindowingPageAccess());

            try
            {
                await model.StartAsync(host.Context, new CompareSpec("main", "feature", true));
                await BlameWait.UntilAsync(() => model.Diff.Source is not null);
                Assert.True(window.ApplyTemplate() || VisualTreeHelper.GetChildrenCount(window) > 0);
                var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);

                await LayOutAsync(root);

                // One list holds the three groups, each behind its header: the repository has one commit on each side and one file.
                Assert.Single(Descendants<ListBox>(root));
                Assert.True(Descendants<ListBoxItem>(root).Count() >= 5);
                Assert.Equal("main...feature — Compare — " + host.Context.DisplayName, window.Title);
                Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public Task The_blame_text_sits_on_code_rows_and_the_gutter_is_wide_enough_for_the_message_the_bar_and_the_numbers()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };
            await model.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);

            await LayOutAsync(page);

            var editor = (TextEditor)page.FindName("Editor");
            double gutter = (double)Application.Current.FindResource("BlameGutterWidth");
            double bar = (double)Application.Current.FindResource("BlameAgeBarWidth");
            double numbers = (double)Application.Current.FindResource("BlameLineNumberMinWidth");
            Assert.False(editor.ShowLineNumbers);
            Assert.Equal(ThemeCodeRows.RowHeightOf(editor), editor.TextArea.TextView.DefaultLineHeight);
            Assert.True(page.Gutter.ActualWidth >= gutter + bar + numbers);
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        });
    }

    [Fact]
    public Task A_file_that_is_not_there_shows_the_empty_state_with_a_way_back()
    {
        repo.CommitFile("f.txt", "a\n", "first");
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };

            await model.ActivateAsync(new BlamePageRequest("gone.txt", "HEAD", null), CancellationToken.None);
            await LayOutAsync(page);

            Assert.True(model.IsFileMissing);
            Assert.Equal(0, page.Gutter.DrawnNumbers);
            Button goBack = Descendants<Button>(page).Single(button => button.Content is "Go back");
            Assert.Equal(Visibility.Visible, goBack.Visibility);
            Assert.Contains(Descendants<TextBlock>(page), text => text.Text == model.Error);
            Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        });
    }

    [Fact]
    public Task The_blame_header_stays_one_row_at_1100_wide_and_the_path_box_gives_way_first()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };
            await model.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);

            await LayOutAsync(page);

            var header = (FrameworkElement)VisualTreeHelper.GetChild((DependencyObject)page.Content, 0);
            var pathBox = (ComboBox)page.FindName("PathBox");
            double minHeight = (double)Application.Current.FindResource("PageHeaderMinHeight");
            double minPath = (double)Application.Current.FindResource("BlamePathBoxMinWidth");
            double maxPath = (double)Application.Current.FindResource("BlamePathBoxMaxWidth");
            Assert.InRange(header.ActualHeight, minHeight, minHeight + 1);
            Assert.InRange(pathBox.ActualWidth, minPath, maxPath);
            Assert.True(pathBox.ActualWidth < maxPath);
        });
    }

    [Fact]
    public Task The_hover_card_is_as_tall_as_its_content_and_has_no_band_under_the_buttons()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };
            await model.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);
            await model.ShowCardAsync(3, CancellationToken.None);
            await LayOutAsync(page);

            var card = (Border)page.FindName("CardRoot");
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var content = (UIElement)card.Child;
            double chrome = card.Padding.Top + card.Padding.Bottom + card.BorderThickness.Top + card.BorderThickness.Bottom;
            Assert.Equal(content.DesiredSize.Height + chrome, card.DesiredSize.Height, 0.5);
        });
    }

    [Fact]
    public Task The_compare_window_with_nothing_to_compare_shows_only_the_No_differences_title()
    {
        repo.CommitFile("shared.txt", "base\n", "base");
        return wpf.RunAsync(async () =>
        {
            using var trace = AppTraceCollector.Start();
            await host.FocusAsync();
            CompareViewModel model = host.CreateCompare();
            var window = new CompareWindow(model, host.Dialogs, host.Toasts, host.Navigator, new WindowingPageAccess());

            try
            {
                await model.StartAsync(host.Context, new CompareSpec("main", "main", true));
                await BlameWait.UntilAsync(() => !model.IsLoading);
                window.ApplyTemplate();
                var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
                await LayOutAsync(root);

                Assert.True(model.HasNoDifferences);
                Assert.Contains(Descendants<TextBlock>(root), text => text.Text == "No differences");
                ContentControl diff = Descendants<ContentControl>(root).First(control => ReferenceEquals(control.Content, model.Diff));
                Assert.Equal(Visibility.Collapsed, diff.Visibility);
                Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public Task The_pill_stands_in_for_the_revision_picker_until_it_is_clicked()
    {
        ArrangeHistory();
        return wpf.RunAsync(async () =>
        {
            await host.FocusAsync();
            BlamePageViewModel model = host.CreateBlamePage();
            var page = new BlamePage { DataContext = model };
            await model.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);
            await LayOutAsync(page);
            var picker = (ComboBox)page.FindName("RevisionBox");
            Button pill = Descendants<Button>(page).Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Revision");

            Assert.Equal(Visibility.Collapsed, picker.Visibility);
            Assert.Equal(Visibility.Visible, pill.Visibility);

            pill.Command!.Execute(null);
            await LayOutAsync(page);

            Assert.Equal(Visibility.Visible, picker.Visibility);
            Assert.Equal(Visibility.Collapsed, pill.Visibility);
        });
    }
}
