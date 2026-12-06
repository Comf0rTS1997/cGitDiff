using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Repo;
using cGitDiff.RichText;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace cGitDiff.Tests.Shell;

/// <summary>The state bar drawn by the real view: its buttons are in the tree, visible and sized, and its colours are the demo's in both themes.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellStateBarViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 200;

    private readonly WpfAppFixture wpf;

    public ShellStateBarViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task A_rebase_bar_from_the_real_source_shows_Resolve_Continue_Skip_and_Abort() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        IReadOnlyList<ShellStateBarEntry> entries = RealSource(scope).Build(ShellSnapshots.InProgress(RepoStateKind.Rebase, 2, 5, "a.txt"));

        FrameworkElement bar = await RenderedAsync(entries);

        Dictionary<string, Wpf.Ui.Controls.Button> buttons = Buttons(bar);
        Assert.Equal(["Resolve 1 conflict", "Continue", "Skip commit", "Abort"], buttons.Keys.ToArray());
        Assert.All(buttons.Values, button => AssertDrawn(button, bar));
        Assert.True(buttons["Resolve 1 conflict"].IsEnabled);
        Assert.False(buttons["Continue"].IsEnabled);
        Assert.True(buttons["Skip commit"].IsEnabled);
        Assert.True(buttons["Abort"].IsEnabled);
        Assert.Equal(ControlAppearance.Primary, buttons["Resolve 1 conflict"].Appearance);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task A_merge_bar_with_nothing_left_to_resolve_shows_Commit_merge_and_Abort_merge() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        IReadOnlyList<ShellStateBarEntry> entries = RealSource(scope).Build(ShellSnapshots.InProgress(RepoStateKind.Merge, 0, 0));

        FrameworkElement bar = await RenderedAsync(entries);

        Dictionary<string, Wpf.Ui.Controls.Button> buttons = Buttons(bar);
        Assert.Equal(["Commit merge", "Abort merge"], buttons.Keys.ToArray());
        Assert.All(buttons.Values, button => AssertDrawn(button, bar));
        Assert.All(buttons.Values, button => Assert.True(button.IsEnabled, $"{((ShellStateBarAction)button.DataContext).Label} is disabled."));
        Assert.Empty(trace.Messages);
    });

    [Theory]
    [InlineData(ThemePreference.Light, ShellStateBarSeverity.Informational, "#1A005FB8", "#FF005FB8", "Info24")]
    [InlineData(ThemePreference.Light, ShellStateBarSeverity.Success, "#1A005FB8", "#FF005FB8", "CheckmarkCircle24")]
    [InlineData(ThemePreference.Dark, ShellStateBarSeverity.Informational, "#2160CDFF", "#FF60CDFF", "Info24")]
    [InlineData(ThemePreference.Light, ShellStateBarSeverity.Warning, "#FFFFF4CE", "#FF9D5D00", "Warning24")]
    [InlineData(ThemePreference.Light, ShellStateBarSeverity.Error, "#FFFDE7E9", "#FFC42B1C", "ErrorCircle24")]
    [InlineData(ThemePreference.Dark, ShellStateBarSeverity.Warning, "#FF433519", "#FFFCE100", "Warning24")]
    [InlineData(ThemePreference.Dark, ShellStateBarSeverity.Error, "#FF442726", "#FFFF99A4", "ErrorCircle24")]
    public Task Each_severity_is_tinted_and_iconed_as_the_demos_infobar_is(ThemePreference theme, ShellStateBarSeverity severity, string background, string iconColour, string symbol) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(theme);
        var entry = new ShellStateBarEntry("bar", severity, "Lead — rest", [new ShellStateBarAction("Go", new CountingCommand())]);

        FrameworkElement bar = await RenderedAsync([entry]);

        Border surface = Descendants<Border>(bar).Single(border => System.Windows.Automation.AutomationProperties.GetAutomationId(border) == "ShellStateBarBar");
        SymbolIcon glyph = Descendants<SymbolIcon>(bar).First();
        Assert.Equal(symbol, glyph.Symbol.ToString());
        Assert.Equal(ColourOf(background), ((SolidColorBrush)surface.Background).Color);
        Assert.Equal(ColourOf(iconColour), ((SolidColorBrush)glyph.Foreground).Color);
        (string softKey, string strongKey) = TokensOf(severity);
        Assert.Same(Application.Current.FindResource(softKey), surface.Background);
        Assert.Same(Application.Current.FindResource(strongKey), glyph.Foreground);

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task An_entry_icon_replaces_the_severity_glyph_and_without_one_the_severity_glyph_shows() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var withIcon = new ShellStateBarEntry("a", ShellStateBarSeverity.Warning, "Merge in progress", []) { Icon = SymbolRegular.BranchCompare24 };
        var without = new ShellStateBarEntry("b", ShellStateBarSeverity.Warning, "Rebase in progress", []);

        FrameworkElement bar = await RenderedAsync([withIcon, without]);

        Assert.Equal(["BranchCompare24", "Warning24"], Descendants<SymbolIcon>(bar).Select(icon => icon.Symbol.ToString()));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task A_path_icon_draws_the_demos_stroke_glyph_in_place_of_the_fluent_one() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var bisect = new ShellStateBarEntry("a", ShellStateBarSeverity.Warning, "Bisect mode", []) { PathIcon = ShellPathIcon.Bisect };
        var commit = new ShellStateBarEntry("b", ShellStateBarSeverity.Informational, "Detached", []) { PathIcon = ShellPathIcon.Commit };
        var plain = new ShellStateBarEntry("c", ShellStateBarSeverity.Warning, "Rebase", []);

        FrameworkElement bar = await RenderedAsync([bisect, commit, plain]);

        System.Windows.Shapes.Path[] paths = Descendants<System.Windows.Shapes.Path>(bar).Where(path => System.Windows.Automation.AutomationProperties.GetAutomationId(path) == "ShellStateBarPathGlyph").ToArray();
        SymbolIcon[] symbols = Descendants<SymbolIcon>(bar).Where(icon => icon.Parent is Grid).ToArray();
        Assert.Equal([Visibility.Visible, Visibility.Visible, Visibility.Collapsed], paths.Select(path => path.Visibility));
        Assert.Equal([Visibility.Collapsed, Visibility.Collapsed, Visibility.Visible], symbols.Select(symbol => symbol.Visibility));
        Assert.Same(Application.Current.FindResource("IconBisectGeometry"), paths[0].Data);
        Assert.Same(Application.Current.FindResource("IconCommitGeometry"), paths[1].Data);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task A_path_icon_takes_the_colour_of_the_severity_like_the_fluent_glyph() => wpf.RunAsync(async () =>
    {
        var entry = new ShellStateBarEntry("a", ShellStateBarSeverity.Warning, "Bisect mode", []) { PathIcon = ShellPathIcon.Bisect };

        FrameworkElement bar = await RenderedAsync([entry]);

        System.Windows.Shapes.Path path = Descendants<System.Windows.Shapes.Path>(bar).Single(candidate => System.Windows.Automation.AutomationProperties.GetAutomationId(candidate) == "ShellStateBarPathGlyph");
        Assert.Same(Application.Current.FindResource("WarnBrush"), path.Stroke);
    });

    [Fact]
    public Task A_bar_text_draws_its_bold_and_code_font_runs_as_inlines() => wpf.RunAsync(async () =>
    {
        RichTextLine text = RichTextLine.Of(RichTextRun.Bold("Bisect mode"), RichTextRun.Plain(" — testing "), RichTextRun.Mono("abc1234"), RichTextRun.Plain("."));
        var entry = new ShellStateBarEntry("bar", ShellStateBarSeverity.Warning, text, []);

        FrameworkElement bar = await RenderedAsync([entry]);

        TextBlock block = Descendants<TextBlock>(bar).Single(candidate => RichTextInlines.GetSource(candidate) is not null);
        System.Windows.Documents.Run[] runs = block.Inlines.OfType<System.Windows.Documents.Run>().ToArray();
        Assert.Equal(["Bisect mode", " — testing ", "abc1234", "."], runs.Select(run => run.Text));
        Assert.Equal([FontWeights.SemiBold, FontWeights.Normal, FontWeights.Normal, FontWeights.Normal], runs.Select(run => run.FontWeight));
        Assert.Equal(Application.Current.FindResource("CodeFontFamily"), runs[2].GetValue(System.Windows.Documents.TextElement.FontFamilyProperty));
        Assert.NotEqual(Application.Current.FindResource("CodeFontFamily"), runs[1].GetValue(System.Windows.Documents.TextElement.FontFamilyProperty));
    });

    [Fact]
    public Task A_bar_made_from_a_plain_string_draws_one_plain_run() => wpf.RunAsync(async () =>
    {
        var entry = new ShellStateBarEntry("bar", ShellStateBarSeverity.Informational, "Detached HEAD at abc1234.", []);

        FrameworkElement bar = await RenderedAsync([entry]);

        TextBlock block = Descendants<TextBlock>(bar).Single(candidate => RichTextInlines.GetSource(candidate) is not null);
        Assert.Equal(["Detached HEAD at abc1234."], block.Inlines.OfType<System.Windows.Documents.Run>().Select(run => run.Text));
    });

    [Fact]
    public void A_string_is_one_plain_run_and_empty_runs_are_dropped()
    {
        Assert.Equal([RichTextRun.Plain("text")], new RichTextLine("text").Runs);
        Assert.Empty(new RichTextLine(string.Empty).Runs);
        Assert.Equal(["a", "b"], RichTextLine.Of(RichTextRun.Plain("a"), RichTextRun.Bold(string.Empty), RichTextRun.Mono("b")).Runs.Select(run => run.Text));
    }

    [Fact]
    public void Runs_combine_bold_and_the_code_font_and_the_text_reads_back_plain()
    {
        RichTextLine text = RichTextLine.Of(RichTextRun.BoldMono("abc1234"), RichTextRun.Bold(" is it"), RichTextRun.Plain(" — msg"));

        Assert.Equal([(true, true), (true, false), (false, false)], text.Runs.Select(run => (run.IsBold, run.IsMono)));
        Assert.Equal("abc1234 is it — msg", text.ToPlain());
        Assert.Equal(text.ToPlain(), text.ToString());
    }

    [Fact]
    public void Any_text_put_in_a_plain_run_stays_plain_whatever_characters_it_holds()
    {
        string message = "**bold** `ticks` " + (char)0xE000 + (char)0xE001;

        RichTextLine text = RichTextLine.Of(RichTextRun.Bold("Lead"), RichTextRun.Plain(message));

        Assert.Equal([RichTextRunStyle.Bold, RichTextRunStyle.Plain], text.Runs.Select(run => run.Style));
        Assert.Equal(message, text.Runs[1].Text);
    }

    [Fact]
    public void A_bar_text_equals_another_with_the_same_runs()
    {
        Assert.Equal(RichTextLine.Of(RichTextRun.Bold("a"), RichTextRun.Plain("b")), RichTextLine.Of(RichTextRun.Bold("a"), RichTextRun.Plain("b")));
        Assert.NotEqual(RichTextLine.Of(RichTextRun.Bold("a")), RichTextLine.Of(RichTextRun.Mono("a")));
    }

    [Fact]
    public void An_entry_with_a_typed_text_keeps_its_plain_form_in_Text_and_its_runs_in_Rich()
    {
        RichTextLine text = RichTextLine.Of(RichTextRun.Bold("Lead"), RichTextRun.Plain(" — rest"));

        var typed = new ShellStateBarEntry("bar", ShellStateBarSeverity.Warning, text, []);
        var plain = new ShellStateBarEntry("bar", ShellStateBarSeverity.Warning, "Lead — rest", []);

        Assert.Equal("Lead — rest", typed.Text);
        Assert.Equal(text, typed.Rich);
        Assert.Equal([RichTextRun.Plain("Lead — rest")], plain.Rich.Runs);
        Assert.Equal(typed.Text, plain.Text);
    }

    [Fact]
    public Task The_icon_and_the_appearance_of_an_action_reach_its_button() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var command = new CountingCommand();
        var entry = new ShellStateBarEntry(
            "bar",
            ShellStateBarSeverity.Warning,
            "Text",
            [
                new ShellStateBarAction("Good", command) { Icon = SymbolRegular.Checkmark24 },
                new ShellStateBarAction("Skip", command) { Appearance = ShellStateBarActionAppearance.Subtle },
                new ShellStateBarAction("End", command) { IsAccent = true },
            ]);

        FrameworkElement bar = await RenderedAsync([entry]);

        Dictionary<string, Wpf.Ui.Controls.Button> buttons = Buttons(bar);
        Assert.Equal([ControlAppearance.Secondary, ControlAppearance.Transparent, ControlAppearance.Primary], buttons.Values.Select(button => button.Appearance));
        Assert.Equal([Visibility.Visible, Visibility.Collapsed, Visibility.Collapsed], buttons.Values.Select(button => Descendants<SymbolIcon>(button).Single().Visibility));
        Assert.Equal("Checkmark24", Descendants<SymbolIcon>(buttons["Good"]).Single().Symbol.ToString());
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public void An_accent_action_and_an_accent_appearance_are_the_same_thing()
    {
        var byFlag = new ShellStateBarAction("Go", new CountingCommand()) { IsAccent = true };
        var byAppearance = new ShellStateBarAction("Go", byFlag.Command) { Appearance = ShellStateBarActionAppearance.Accent };

        Assert.Equal(byFlag, byAppearance);
        Assert.True(byAppearance.IsAccent);
        Assert.False(new ShellStateBarAction("Go", byFlag.Command).IsAccent);
        Assert.False(new ShellStateBarAction("Go", byFlag.Command) { Appearance = ShellStateBarActionAppearance.Subtle }.IsAccent);
    }

    private static (string Soft, string Strong) TokensOf(ShellStateBarSeverity severity)
    {
        return severity switch
        {
            ShellStateBarSeverity.Warning => ("WarnSoftBrush", "WarnBrush"),
            ShellStateBarSeverity.Error => ("DangerSoftBrush", "DangerBrush"),
            _ => ("AccentSoftBrush", "AccentBrush"),
        };
    }

    private static ShellRepoStateBarSource RealSource(IServiceScope scope)
    {
        return scope.ServiceProvider.GetServices<IShellStateBarSource>().OfType<ShellRepoStateBarSource>().Single();
    }

    private static Color ColourOf(string hex)
    {
        return (Color)ColorConverter.ConvertFromString(hex);
    }

    private static async Task<FrameworkElement> RenderedAsync(IReadOnlyList<ShellStateBarEntry> entries)
    {
        var source = new FakeStateBarSource { Entries = entries };
        var model = new ShellStateBarViewModel([source], new FakeUiDispatcher());
        var bar = new ShellStateBar { DataContext = model };
        bar.Measure(new Size(LayoutWidth, LayoutHeight));
        bar.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        bar.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        bar.Measure(new Size(LayoutWidth, LayoutHeight));
        bar.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        bar.UpdateLayout();
        return bar;
    }

    private static Dictionary<string, Wpf.Ui.Controls.Button> Buttons(DependencyObject root)
    {
        return Descendants<Wpf.Ui.Controls.Button>(root)
            .Where(button => button.DataContext is ShellStateBarAction)
            .ToDictionary(button => ((ShellStateBarAction)button.DataContext).Label);
    }

    private static void AssertDrawn(Wpf.Ui.Controls.Button button, DependencyObject root)
    {
        for (DependencyObject? current = button; current is not null && current != root; current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement element)
            {
                Assert.True(element.Visibility == Visibility.Visible, $"{((ShellStateBarAction)button.DataContext).Label} is hidden by {current.GetType().Name}.");
            }
        }

        Assert.True(button.ActualWidth > 0 && button.ActualHeight > 0, $"{((ShellStateBarAction)button.DataContext).Label} has no size.");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int index = 0; index < count; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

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
}
