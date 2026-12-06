using System.Windows;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.Diff;

/// <summary>Tests for showing the whole file or the collapsed regions: a display choice over the same hunks, set by a setting, flipped by a header button and a palette command, and kept per view.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffWholeFileToggleTests : IDisposable
{
    private const int HunksInTheSample = 2;
    private const int GapsInTheSample = 2;
    private const int WaitMilliseconds = 20;
    private const int WaitRounds = 250;

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();
    private readonly FakeToastService toasts = new();

    public DiffWholeFileToggleTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        harness.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private DiffViewModel Vm => harness.ViewModel;

    private void Collapse(bool collapse)
    {
        harness.Settings.Update<DiffSettings>(current => current with { CollapseUnchanged = collapse });
        Vm.AttachToSettings();
    }

    private PaletteCommand WholeFileCommand()
    {
        return Assert.Single(new DiffPaletteCommands(harness.Settings, harness.Active, toasts).GetCommands(), command => command.Id == "diff.toggleWholeFile");
    }

    private static int Count(DiffPaneModel pane, DiffRowKind kind)
    {
        return pane.Rows.Count(row => row.Kind == kind);
    }

    private static int FileLinesShown(DiffPaneModel pane)
    {
        return pane.Rows.Where(row => row.Kind == DiffRowKind.Code && row.NewLineNumber > 0).Select(row => row.NewLineNumber).Distinct().Count();
    }

    // The new side is read and split after the diff arrives, so the document that shows it comes a little later.
    private async Task LoadedAsync()
    {
        await harness.LoadAsync(harness.Unstaged);
        await UntilAsync(() => Vm.IsWholeFile ? IsWholeShown() : IsCollapsedShown());
    }

    private async Task UntilAsync(Func<bool> condition)
    {
        for (int round = 0; round < WaitRounds && !condition(); round++)
        {
            await Task.Delay(WaitMilliseconds);
        }

        Assert.True(condition(), "The view model did not reach the expected state in time.");
    }

    private bool IsWholeShown()
    {
        return Vm.Document is { } document && Count(document.Primary, DiffRowKind.Gap) == 0 && Count(document.Primary, DiffRowKind.Code) >= DiffSamples.TotalLines;
    }

    private bool IsCollapsedShown()
    {
        return Vm.Document is { } document && Count(document.Primary, DiffRowKind.Gap) == GapsInTheSample;
    }

    [Fact]
    public async Task A_diff_opens_with_the_unchanged_regions_shown_between_the_same_hunks_unless_the_setting_asks_to_collapse()
    {
        Assert.False(harness.Settings.Get<DiffSettings>().CollapseUnchanged);
        Vm.SetModeCommand.Execute(DiffViewMode.Inline);

        await LoadedAsync();

        DiffPaneModel pane = Vm.Document!.Primary;
        Assert.True(Vm.IsWholeFile);
        Assert.Equal("Collapse unchanged regions", Vm.WholeFileToolTip);
        Assert.Equal(DiffOptions.Standard, harness.Diffs.Requests[^1].Options);
        Assert.Equal(HunksInTheSample, Vm.Source!.Hunks.Length);
        Assert.Equal(HunksInTheSample, Count(pane, DiffRowKind.HunkHeader));
        Assert.Equal(0, Count(pane, DiffRowKind.Gap));
        Assert.Equal(DiffSamples.TotalLines, FileLinesShown(pane));
    }

    [Fact]
    public async Task With_the_setting_on_a_diff_opens_with_its_unchanged_regions_collapsed()
    {
        Collapse(true);

        await LoadedAsync();

        DiffPaneModel pane = Vm.Document!.Primary;
        Assert.False(Vm.IsWholeFile);
        Assert.Equal("Show whole file", Vm.WholeFileToolTip);
        Assert.Equal(HunksInTheSample, Count(pane, DiffRowKind.HunkHeader));
        Assert.Equal(GapsInTheSample, Count(pane, DiffRowKind.Gap));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_button_flips_the_view_either_way_without_asking_git_again_or_reading_the_file_again(bool collapsedByDefault)
    {
        Collapse(collapsedByDefault);
        await LoadedAsync();
        bool startedWhole = Vm.IsWholeFile;

        Vm.ToggleWholeFileCommand.Execute(null);

        DiffPaneModel flipped = Vm.Document!.Primary;
        Assert.Equal(!startedWhole, Vm.IsWholeFile);
        Assert.Equal(startedWhole ? GapsInTheSample : 0, Count(flipped, DiffRowKind.Gap));
        Assert.Equal(HunksInTheSample, Count(flipped, DiffRowKind.HunkHeader));

        Vm.ToggleWholeFileCommand.Execute(null);

        Assert.Equal(startedWhole, Vm.IsWholeFile);
        Assert.Equal(HunksInTheSample, Count(Vm.Document!.Primary, DiffRowKind.HunkHeader));
        Assert.Single(harness.Diffs.Requests);
        Assert.Equal(1, harness.Contents.Reads);
        Assert.Equal(collapsedByDefault, harness.Settings.Get<DiffSettings>().CollapseUnchanged);
    }

    [Fact]
    public async Task Collapsing_a_view_goes_back_to_the_normal_collapsed_view_even_after_regions_were_opened_by_hand()
    {
        Collapse(true);
        await LoadedAsync();
        await Vm.ExpandCommand.ExecuteAsync(new DiffExpandRequest(1, DiffExpandDirection.All));
        Assert.Equal(1, Count(Vm.Document!.Primary, DiffRowKind.Gap));

        Vm.ToggleWholeFileCommand.Execute(null);
        Assert.Equal(0, Count(Vm.Document!.Primary, DiffRowKind.Gap));

        Vm.ToggleWholeFileCommand.Execute(null);
        Assert.Equal(GapsInTheSample, Count(Vm.Document!.Primary, DiffRowKind.Gap));
    }

    [Fact]
    public async Task Switching_between_inline_and_split_never_changes_the_hunks_or_the_choice()
    {
        await LoadedAsync();

        foreach (DiffViewMode mode in new[] { DiffViewMode.Inline, DiffViewMode.Split, DiffViewMode.Inline })
        {
            Vm.SetModeCommand.Execute(mode);

            Assert.True(Vm.IsWholeFile);
            Assert.Equal(HunksInTheSample, Count(Vm.Document!.Primary, DiffRowKind.HunkHeader));
            Assert.Equal(0, Count(Vm.Document.Primary, DiffRowKind.Gap));
        }

        Vm.ToggleWholeFileCommand.Execute(null);

        foreach (DiffViewMode mode in new[] { DiffViewMode.Split, DiffViewMode.Inline })
        {
            Vm.SetModeCommand.Execute(mode);

            Assert.False(Vm.IsWholeFile);
            Assert.Equal(HunksInTheSample, Count(Vm.Document!.Primary, DiffRowKind.HunkHeader));
            Assert.Equal(GapsInTheSample, Count(Vm.Document.Primary, DiffRowKind.Gap));
        }
    }

    [Fact]
    public async Task The_choice_survives_a_reload_another_file_and_an_unrelated_setting_change()
    {
        await LoadedAsync();
        Vm.ToggleWholeFileCommand.Execute(null);
        Assert.False(Vm.IsWholeFile);

        Vm.ToggleWordDiffCommand.Execute(null);
        await Vm.ReloadCommand.ExecuteAsync(null);
        Vm.Source = DiffSamples.TwoHunks() with { OldPath = "other" };

        Assert.False(Vm.IsWholeFile);
        Assert.Equal(HunksInTheSample, Count(Vm.Document!.Primary, DiffRowKind.HunkHeader));
    }

    [Fact]
    public async Task Changing_the_default_in_the_settings_moves_a_view_to_it()
    {
        await LoadedAsync();
        Assert.True(Vm.IsWholeFile);

        Collapse(true);

        Assert.False(Vm.IsWholeFile);
        Assert.Equal(GapsInTheSample, Count(Vm.Document!.Primary, DiffRowKind.Gap));

        Collapse(false);

        Assert.True(Vm.IsWholeFile);
        Assert.Equal(0, Count(Vm.Document!.Primary, DiffRowKind.Gap));
    }

    [Fact]
    public async Task The_palette_command_flips_the_view_the_user_touched_last_and_has_no_gesture()
    {
        await LoadedAsync();
        harness.Active.Activate(Vm);
        PaletteCommand command = WholeFileCommand();

        Assert.Null(command.Gesture);
        Assert.True(command.CheckAvailable());
        Assert.True(Vm.IsWholeFile);

        command.Command.Execute(null);

        Assert.False(Vm.IsWholeFile);
    }

    [Fact]
    public Task The_header_holds_a_demo_styled_icon_button_whose_icon_and_tooltip_follow_the_state() => wpf.RunAsync(async () =>
    {
        await LoadedAsync();
        var view = new DiffView { DataContext = Vm };
        view.Measure(new Size(1000, 300));
        view.Arrange(new Rect(0, 0, 1000, 300));
        view.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        view.UpdateLayout();
        var button = (Wpf.Ui.Controls.Button)view.FindName("WholeFileButton");
        var icon = (SymbolIcon)button.Content;

        Assert.Same(Application.Current.Resources["IbStyle"], button.Style);
        Assert.Equal(Vm.WholeFileToolTip, button.ToolTip);
        Assert.Equal(SymbolRegular.ArrowMinimizeVertical24, icon.Symbol);
        Assert.Same(Vm.ToggleWholeFileCommand, button.Command);

        Vm.ToggleWholeFileCommand.Execute(null);
        view.UpdateLayout();

        Assert.Equal(SymbolRegular.ArrowMaximizeVertical24, icon.Symbol);
        Assert.Equal("Show whole file", button.ToolTip);
    });
}
