using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Blame;
using cGitDiff.Diff;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.History;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Search;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Blame;

/// <summary>Ctrl+F in the blame text: the search panel opens, finds and takes the colours of the theme; built on the shared dispatcher and never shown.</summary>
[Collection(WpfCollection.Name)]
public sealed class BlameSearchTests : IDisposable
{
    private const double Width = 1000;
    private const double Height = 600;
    private const string SearchStyleKey = "SearchPanelStyle";
    private const string SearchMarkerKey = "SearchPanelMarkerBrush";
    private const string SourceText = "alpha one\nbeta two\ngamma three\nbeta four\n";

    private readonly WpfAppFixture wpf;
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;

    public BlameSearchTests(WpfAppFixture wpf)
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

    private static Color ColorOf(object? brush)
    {
        return Assert.IsType<SolidColorBrush>(brush).Color;
    }

    private static Color ThemeColor(string key)
    {
        return ColorOf(Application.Current.FindResource(key));
    }

    private static T? FirstDescendant<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                return match;
            }

            if (FirstDescendant<T>(child) is { } inner)
            {
                return inner;
            }
        }

        return null;
    }

    // The page sits in an adorner decorator, as it does in a window, because the search panel is shown in the adorner layer.
    private async Task<(BlamePage Page, BlamePageViewModel Model, AdornerDecorator Root)> OpenPageAsync()
    {
        repo.CommitFile("f.txt", SourceText, "first");
        await host.FocusAsync();
        BlamePageViewModel model = host.CreateBlamePage();
        var page = new BlamePage { DataContext = model };
        var root = new AdornerDecorator { Child = page };
        await model.ActivateAsync(new BlamePageRequest("f.txt", "HEAD", null), CancellationToken.None);
        await LayOutAsync(root);
        return (page, model, root);
    }

    [Fact]
    public Task The_find_command_opens_the_search_panel_and_a_pattern_selects_the_next_match() => wpf.RunAsync(async () =>
    {
        (BlamePage page, _, _) = await OpenPageAsync();
        var editor = (TextEditor)page.FindName("Editor");
        Assert.True(page.Search.IsClosed);

        ApplicationCommands.Find.Execute(null, page);
        page.Search.SearchPattern = "beta";

        Assert.False(page.Search.IsClosed);
        Assert.Equal("beta", editor.SelectedText);
        Assert.Equal(2, editor.Document.GetLineByOffset(editor.SelectionStart).LineNumber);

        page.Search.FindNext();

        Assert.Equal(4, editor.Document.GetLineByOffset(editor.SelectionStart).LineNumber);
    });

    [Fact]
    public Task The_search_panel_closes_again_and_a_one_line_selection_seeds_the_pattern() => wpf.RunAsync(async () =>
    {
        (BlamePage page, _, _) = await OpenPageAsync();
        var editor = (TextEditor)page.FindName("Editor");
        editor.Select(editor.Document.GetLineByNumber(3).Offset, 5);

        ApplicationCommands.Find.Execute(null, page);
        string seeded = page.Search.SearchPattern;
        page.Search.Close();

        Assert.Equal("gamma", seeded);
        Assert.True(page.Search.IsClosed);
    });

    [Fact]
    public Task The_palette_entry_opens_the_search_panel_of_the_blame_page_and_needs_no_gesture() => wpf.RunAsync(async () =>
    {
        (BlamePage page, BlamePageViewModel model, _) = await OpenPageAsync();
        var navigator = new HistoryFakeNavigator { CurrentPage = model };
        var palette = new BlamePaletteCommands(host.Launcher, new BlameFocusedFile(navigator, new DiffActiveView()), host.Toasts);
        PaletteCommand find = palette.GetCommands().Single(command => command.Id == BlamePaletteCommands.FindId);

        find.Command.Execute(null);

        Assert.Null(find.Gesture);
        Assert.False(find.IsBisectSafe);
        Assert.True(find.CheckAvailable());
        Assert.False(page.Search.IsClosed);
    });

    [Fact]
    public void The_palette_entry_is_hidden_while_another_page_is_shown()
    {
        var navigator = new HistoryFakeNavigator();
        var palette = new BlamePaletteCommands(host.Launcher, new BlameFocusedFile(navigator, new DiffActiveView()), host.Toasts);

        PaletteCommand find = palette.GetCommands().Single(command => command.Id == BlamePaletteCommands.FindId);

        Assert.False(find.CheckAvailable());
    }

    [Theory]
    [InlineData(ThemePreference.Light, ThemePreference.Dark)]
    [InlineData(ThemePreference.Dark, ThemePreference.Light)]
    public Task The_search_panel_takes_its_colours_from_the_theme_and_follows_a_theme_change(ThemePreference first, ThemePreference second) => wpf.RunAsync(async () =>
    {
        using var app = new AppTestComposition();
        var themes = app.Provider.GetRequiredService<IThemeService>();
        themes.SetPreference(first);
        (BlamePage page, _, AdornerDecorator root) = await OpenPageAsync();

        // A window that is never shown still receives the resource change of a theme switch, which a bare element tree would not.
        var window = new Window { Content = root };

        try
        {
            ApplicationCommands.Find.Execute(null, page);
            await LayOutAsync(root);
            Border panelRoot = FirstDescendant<Border>(page.Search)!;

            AssertThemed(page.Search, panelRoot);
            Color before = ColorOf(panelRoot.Background);

            themes.SetPreference(second);
            await LayOutAsync(root);

            AssertThemed(page.Search, panelRoot);
            Assert.NotEqual(before, ColorOf(panelRoot.Background));
        }
        finally
        {
            window.Content = null;
            window.Close();
            themes.SetPreference(ThemePreference.Light);
        }
    });

    [Fact]
    public Task The_shell_window_has_an_adorner_layer_for_the_search_panel_to_appear_in() => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        using IServiceScope scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();

        try
        {
            window.ApplyTemplate();

            Assert.NotNull(FirstDescendant<AdornerDecorator>(window));
        }
        finally
        {
            window.Close();
        }
    });

    private static void AssertThemed(SearchPanel panel, Border panelRoot)
    {
        Assert.Same(Application.Current.FindResource(SearchStyleKey), panel.Style);
        AssertColor("background", ThemeColor("FlyoutBrush"), ColorOf(panelRoot.Background));
        AssertColor("border", ThemeColor("StrokeBrush"), ColorOf(panelRoot.BorderBrush));
        Assert.Same(Application.Current.FindResource(SearchMarkerKey), panel.MarkerBrush);
    }

    private static void AssertColor(string what, Color expected, Color actual)
    {
        Assert.True(expected == actual, $"{what}: the theme has {expected}, the search panel has {actual}");
    }
}
