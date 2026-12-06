using System.Windows.Shapes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Rebase;
using cGitDiff.Rebase;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Pickers;
using cGitDiff.Tests.Support;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Rebase;

/// <summary>Builds the rebase editor and message dialogs over real view models, lays them out, reads back what they drew and fails on any binding or resource error.</summary>
[Collection(WpfCollection.Name)]
public sealed class RebaseViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;
    private const string Todo = "pick 1111111 # first\npick 2222222 # second\nexec make test\npick 3333333 # third\n";

    private readonly WpfAppFixture wpf;

    public RebaseViewTests(WpfAppFixture wpf)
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
    public Task The_editor_shows_a_row_per_line_and_the_inline_message_of_a_reword(ThemePreference theme) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(theme);
        var todos = new RebaseTodoService();
        var model = new RebaseTodoDialogViewModel(todos.Parse(Todo), todos, id => Task.FromResult("the message of " + id));
        model.Rows[1].Action = RebaseTodoAction.Reword;
        await PickerWait.UntilAsync(() => model.Rows[1].Message is not null);

        var view = new RebaseTodoDialogContent { DataContext = model };
        await LayOutAsync(view);
        DrawingRecording.OfDrawn(view);

        Assert.Equal(4, Descendants<ListBoxItem>(view).Count());
        Assert.Contains(Descendants<TextBox>(view), box => box.Text == "the message of 2222222" && box.Visibility == Visibility.Visible);
        Assert.Equal(3, Descendants<ComboBox>(view).Count(box => box.Visibility == Visibility.Visible));
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_message_dialog_shows_the_text_and_follows_the_view_model() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        var model = new RebaseMessageDialogViewModel("joined message\n");
        var view = new RebaseMessageDialogContent { DataContext = model };

        await LayOutAsync(view);

        Assert.Equal("joined message\n", Descendants<TextBox>(view).Single().Text);
        Assert.True(model.CanConfirm);
        model.Text = "  ";
        Assert.False(model.CanConfirm);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_window_of_the_fallback_editor_loads_the_file_text() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        var window = new RebaseEditorFallbackWindow();
        try
        {
            window.Configure("Rebase todo list", Todo);
            window.ApplyTemplate();
            var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            await LayOutAsync(root);

            Assert.Equal(Todo, Descendants<TextBox>(root).Single().Text);
            Assert.Equal("Rebase todo list", window.Title);
        }
        finally
        {
            window.Close();
        }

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
    public Task A_dropped_row_is_struck_through_and_the_drop_target_shows_its_accent_line() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        var todos = new RebaseTodoService();
        var model = new RebaseTodoDialogViewModel(todos.Parse(Todo), todos, id => Task.FromResult("the message of " + id));
        model.Rows[1].Action = RebaseTodoAction.Drop;
        var view = new RebaseTodoDialogContent { DataContext = model };
        await LayOutAsync(view);
        var items = Descendants<ListBoxItem>(view).ToList();

        var struck = Descendants<TextBlock>(items[1]).First(text => text.Text == "second");
        var line = (Rectangle)items[0].Template.FindName("DropLine", items[0]);
        Assert.Equal(Visibility.Collapsed, line.Visibility);
        RebaseRowDrop.SetIsTarget(items[0], true);
        await LayOutAsync(view);

        Assert.Equal(TextDecorations.Strikethrough, struck.TextDecorations);
        Assert.Equal(Visibility.Visible, line.Visibility);
        Assert.DoesNotContain(Descendants<TextBlock>(items[0]), text => text.TextDecorations.Count > 0);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task The_row_shows_the_drag_icon_the_intro_line_and_a_lowercase_action_selector() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        var todos = new RebaseTodoService();
        var model = new RebaseTodoDialogViewModel(todos.Parse(Todo), todos, id => Task.FromResult("m"));
        var view = new RebaseTodoDialogContent { DataContext = model };

        await LayOutAsync(view);

        Assert.Contains(Descendants<TextBlock>(view), text => text.Text.StartsWith("Oldest first. Git runs the rebase", StringComparison.Ordinal));
        Assert.Contains(Descendants<Wpf.Ui.Controls.SymbolIcon>(view), icon => icon.Symbol == Wpf.Ui.Controls.SymbolRegular.ReOrderDotsVertical24);
        var combo = Descendants<ComboBox>(view).First(box => box.Visibility == Visibility.Visible);
        Assert.Equal(92, combo.Width);
        Assert.Equal(28, combo.Height);

        var shown = Descendants<ContentPresenter>(combo).First(presenter => presenter.ContentTemplate is not null);

        foreach (string name in new[] { "squash", "reword", "fixup" })
        {
            var text = new FormattedText(name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(combo.FontFamily, combo.FontStyle, combo.FontWeight, combo.FontStretch), combo.FontSize, Brushes.Black, 1);
            Assert.True(text.Width <= shown.ActualWidth, $"{name} is {text.Width:0} wide but the box shows {shown.ActualWidth:0}");
        }

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });
}
