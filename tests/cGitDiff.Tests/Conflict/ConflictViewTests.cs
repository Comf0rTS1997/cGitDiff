using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Conflict;
using cGitDiff.Core.Conflict;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Tests.Support;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit.Search;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Conflict;

/// <summary>Builds the real Conflict page over a real view model, lays it out, reads back what it drew and fails on any binding or resource error.</summary>
[Collection(WpfCollection.Name)]
public sealed class ConflictViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;

    public ConflictViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task The_page_shows_the_panes_the_chunks_and_the_use_buttons_without_errors(ThemePreference theme) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(theme);
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt", "b.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);

        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);
        DrawingRecording.OfDrawn(page);

        var panes = Descendants<ConflictTextPane>(page).ToDictionary(pane => pane.Kind);
        Assert.Equal(4, panes.Count);
        Assert.Equal("main\n", panes[ConflictPaneKind.Ours].Document.Text);
        Assert.Equal("side\n", panes[ConflictPaneKind.Theirs].Document.Text);
        Assert.Contains("<<<<<<<", panes[ConflictPaneKind.Result].Document.Text);
        Assert.True(panes[ConflictPaneKind.Ours].IsReadOnly);
        Assert.False(panes[ConflictPaneKind.Result].IsReadOnly);
        Assert.Equal(["a.txt", "b.txt"], Descendants<ComboBox>(page).Single().Items.Cast<ConflictFileItem>().Select(file => file.Path));
        Assert.True(panes[ConflictPaneKind.Ours].Renderer.DrawnLines > 0);
        Assert.Equal(1, panes[ConflictPaneKind.Ours].Bars.BarCount);
        Assert.Equal(1, panes[ConflictPaneKind.Result].Bars.BarCount);
        Assert.False(panes[ConflictPaneKind.Ours].ShowLineNumbers);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task Choosing_a_chunk_updates_the_result_pane_and_typing_in_it_reaches_the_view_model() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);
        ConflictTextPane result = Descendants<ConflictTextPane>(page).Single(pane => pane.Kind == ConflictPaneKind.Result);

        model.UseChunkCommand.Execute(new ConflictChunkChoice(0, ConflictResolution.Theirs));
        await LayOutAsync(page);

        Assert.Equal("side\n", result.Document.Text);
        Assert.Equal(1, result.Choices?.Count);

        result.Document.Text = "typed by hand\n";
        await LayOutAsync(page);

        Assert.Equal("Result edited by hand", model.StatusText);
        Assert.Equal("typed by hand\n", model.ResultPane.Text);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task A_file_one_side_deleted_shows_the_action_panel_instead_of_the_panes() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.Repo.CommitFile("a.txt", "base\n", "base");
        host.Repo.CheckoutNew("side");
        host.Repo.CommitFile("a.txt", "changed\n", "side changes");
        host.Repo.Checkout("main");
        host.Repo.Git("rm", "-q", "a.txt");
        host.Repo.Commit("main deletes");
        host.Repo.Merge("side", true);
        ConflictViewModel model = await host.OpenPageAsync(null);

        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);

        Assert.True(model.IsActionPanelVisible);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_empty_state_shows_when_nothing_is_in_conflict() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.Repo.CommitFile("a.txt", "one\n", "first");
        ConflictViewModel model = await host.OpenPageAsync(null);

        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);

        Assert.True(model.IsEmpty);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int i = 0; i < count; i++)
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

    [Fact]
    public Task Every_pane_has_a_find_panel_themed_by_the_conflict_style_and_ctrl_f_opens_it() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);
        var panes = Descendants<ConflictTextPane>(page).ToList();

        Assert.Equal(4, panes.Count);
        Assert.All(panes, pane => Assert.True(pane.Search.IsClosed));
        Assert.All(panes, pane => Assert.NotNull(pane.Search.Style));
        Assert.All(panes, pane => Assert.Contains(pane.Search.Style.Setters.OfType<Setter>(), setter => setter.Property == SearchPanel.MarkerBrushProperty));

        ApplicationCommands.Find.Execute(null, panes[1].TextArea);

        Assert.False(panes[1].Search.IsClosed);
        Assert.True(panes[0].Search.IsClosed);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task Ctrl_f_outside_a_pane_and_the_palette_open_the_find_panel_of_the_pane_used_last() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);
        var panes = Descendants<ConflictTextPane>(page).ToDictionary(pane => pane.Kind);

        ApplicationCommands.Find.Execute(null, page);
        Assert.False(panes[ConflictPaneKind.Result].Search.IsClosed);
        panes[ConflictPaneKind.Result].Search.Close();

        page.NoteFocus(panes[ConflictPaneKind.Theirs]);
        model.RequestFind();

        Assert.False(panes[ConflictPaneKind.Theirs].Search.IsClosed);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task Each_chunk_has_a_bar_with_real_buttons_and_the_demo_tints() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);
        var panes = Descendants<ConflictTextPane>(page).ToDictionary(pane => pane.Kind);
        var oursBar = panes[ConflictPaneKind.Ours].Bars.BarOf(0)!;
        var resultBar = panes[ConflictPaneKind.Result].Bars.BarOf(0)!;

        Assert.Equal(["Use ours"], ButtonTexts(oursBar));
        Assert.Contains(Descendants<TextBlock>(oursBar), text => text.Text == "1 line");
        Assert.Equal(["Ours", "Theirs", "Both", "Both, theirs first"], ButtonTexts(resultBar));
        Assert.Contains(Descendants<TextBlock>(resultBar), text => text.Text == "Unresolved");
        Assert.Same(Token("AccentSoftBrush"), panes[ConflictPaneKind.Ours].TintOf(0));
        Assert.Same(Token("TheirsBrush"), panes[ConflictPaneKind.Theirs].TintOf(0));
        Assert.Same(Token("WarnSoftBrush"), panes[ConflictPaneKind.Result].TintOf(0));

        var useOurs = Descendants<Wpf.Ui.Controls.Button>(oursBar).Single();
        Assert.True(useOurs.Command.CanExecute(useOurs.CommandParameter));
        useOurs.Command.Execute(useOurs.CommandParameter);
        await LayOutAsync(page);

        Assert.Equal("main\n", panes[ConflictPaneKind.Result].Document.Text);
        Assert.Same(Token("AddLineBrush"), panes[ConflictPaneKind.Result].TintOf(0));
        resultBar = panes[ConflictPaneKind.Result].Bars.BarOf(0)!;
        Assert.Contains(Descendants<TextBlock>(resultBar), text => text.Text == "Resolved with ours");
        Assert.Equal(["Reset"], ButtonTexts(resultBar));
        Assert.Equal(["Use ours"], ButtonTexts(panes[ConflictPaneKind.Ours].Bars.BarOf(0)!));
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_header_selector_replaces_the_list_and_ctrl_page_down_steps_to_the_next_file() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt", "b.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);

        Assert.Empty(Descendants<ListBox>(page));
        var selector = Descendants<ComboBox>(page).Single();
        Assert.Equal("a.txt", ((ConflictFileItem)selector.SelectedItem).Path);
        Assert.Contains(Descendants<TextBlock>(page), text => text.Text == "Resolve conflicts");
        Assert.Contains(Descendants<TextBlock>(page), text => text.Text.EndsWith("file 1 of 2", StringComparison.Ordinal));
        var down = page.InputBindings.OfType<KeyBinding>().Single(binding => binding is { Key: Key.PageDown, Modifiers: ModifierKeys.Control });
        var up = page.InputBindings.OfType<KeyBinding>().Single(binding => binding is { Key: Key.PageUp, Modifiers: ModifierKeys.Control });
        Assert.Same(model.NextFileCommand, down.Command);
        Assert.Same(model.PreviousFileCommand, up.Command);

        down.Command.Execute(null);
        await model.PendingLoad;
        await LayOutAsync(page);

        Assert.Equal("b.txt", ((ConflictFileItem)selector.SelectedItem).Path);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_panes_have_no_line_numbers_an_inset_margin_dividers_and_the_shared_splitter_style() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);

        foreach (ConflictTextPane pane in Descendants<ConflictTextPane>(page))
        {
            Assert.DoesNotContain(pane.TextArea.LeftMargins, margin => margin is ICSharpCode.AvalonEdit.Editing.LineNumberMargin);
            Assert.Contains(pane.TextArea.LeftMargins, margin => margin is ConflictInsetMargin);
        }

        Assert.All(Descendants<GridSplitter>(page), splitter => Assert.Same(Token("PaneSplitterStyle"), splitter.Style));
        Assert.Contains(Descendants<Border>(page), border => ReferenceEquals(border.BorderBrush, Token("DividerBrush")) && border.BorderThickness.Right == 1);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_empty_state_shows_the_title_the_text_and_the_continue_button_when_an_operation_is_stopped() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.Repo.CommitFile("a.txt", "one\n", "first");
        host.Monitor.Set(ShellSnapshots.InProgress(RepoStateKind.Merge, 0, 0));
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };

        await LayOutAsync(page);

        Assert.Contains(Descendants<TextBlock>(page), text => text.Text == "Conflicts");
        Assert.Contains(Descendants<TextBlock>(page), text => text.Text == "All conflicts resolved");
        var button = Descendants<Wpf.Ui.Controls.Button>(page).Single(candidate => Equals(candidate.Content, "Commit merge"));
        Assert.True(button.IsVisible || button.Visibility == Visibility.Visible);
        Assert.Equal(Wpf.Ui.Controls.ControlAppearance.Primary, button.Appearance);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    private static object? Token(string key)
    {
        return Application.Current.Resources[key];
    }

    private static List<string?> ButtonTexts(DependencyObject root)
    {
        return Descendants<Wpf.Ui.Controls.Button>(root).Select(button => button.Content?.ToString()).ToList();
    }

    [Fact]
    public Task Opening_a_file_scrolls_every_pane_to_its_first_chunk_so_the_bars_are_in_view() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        string text = string.Join("\n", Enumerable.Range(1, 120).Select(number => $"line {number}")) + "\n";
        host.Repo.CommitFile("a.txt", text, "base");
        host.Repo.CheckoutNew("side");
        host.Repo.CommitFile("a.txt", text.Replace("line 100\n", "side 100\n"), "side");
        host.Repo.Checkout("main");
        host.Repo.CommitFile("a.txt", text.Replace("line 100\n", "main 100\n"), "main");
        host.Repo.Merge("side", true);
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };

        await LayOutAsync(page);

        var panes = Descendants<ConflictTextPane>(page).Where(pane => pane.Kind != ConflictPaneKind.Base).ToList();
        Assert.All(panes, pane => Assert.True(pane.TextArea.TextView.VerticalOffset > 0, $"{pane.Kind} stayed at the top"));
        Assert.All(panes, pane => Assert.Equal(1, pane.Bars.BarCount));
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_chunk_bars_use_the_chrome_font_while_the_code_beside_them_stays_in_the_code_font() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ConflictTestHost();
        host.MergeWithConflicts("a.txt");
        ConflictViewModel model = await host.OpenPageAsync(null);
        var page = new ConflictPage { DataContext = model };
        await LayOutAsync(page);
        var panes = Descendants<ConflictTextPane>(page).ToDictionary(pane => pane.Kind);
        string chrome = ((FontFamily)Token("FontFamily")!).Source;

        foreach (ConflictPaneKind kind in new[] { ConflictPaneKind.Ours, ConflictPaneKind.Theirs, ConflictPaneKind.Result })
        {
            var bar = panes[kind].Bars.BarOf(0)!;
            Assert.Equal(chrome, TextElement.GetFontFamily(bar).Source);
            Assert.Equal((double)Token("FontSizeCaption")!, TextElement.GetFontSize(bar));
            Assert.All(Descendants<TextBlock>(bar), text => Assert.Equal(chrome, text.FontFamily.Source));
            Assert.All(Descendants<Wpf.Ui.Controls.Button>(bar), button => Assert.Equal(chrome, button.FontFamily.Source));
            Assert.NotEqual(chrome, panes[kind].FontFamily.Source);
        }

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });
}
