using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Changes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Stash;
using cGitDiff.Themes;

namespace cGitDiff.Tests.Changes;

/// <summary>The slide over a laid-out Changes list: the ghost, the hidden row it lands on, the end, the interruptions, the caps and the faults.</summary>
[Collection(WpfCollection.Name)]
public sealed class ChangesSlideViewTests : IDisposable
{
    private const double ListWidth = 400;
    private const double ListHeight = 500;
    private const double Frame = 1.0 / 60;
    private const double LimitSeconds = 2;
    private const double Tolerance = 0.5;
    private const int ManyFiles = 60;
    private const int StageAllFiles = 100;
    private const double MiddleOffset = 800;
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly WpfAppFixture wpf;

    public ChangesSlideViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task Staging_a_visible_file_slides_a_ghost_from_its_row_to_its_new_row_which_shows_once_the_ghost_lands() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        Rect source = ChangesSlideRows.BoundsIn(view.RowOf(ChangesGroupKind.Unstaged, "c.txt"), view.Overlay);

        await MoveAsync(host, view, "Staged|c.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("c.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));

        ChangesSlideFlight flight = Assert.Single(view.Overlay.Flights);
        ListBoxItem landing = view.RowOf(ChangesGroupKind.Staged, "c.txt");
        Rect target = ChangesSlideRows.BoundsIn(landing, view.Overlay);
        Assert.Equal("c.txt", flight.Move.Path);
        Assert.Contains(flight.Ghost.Element, view.Overlay.Children.Cast<UIElement>());
        Assert.Equal(source.TopLeft, flight.Ghost.Position);
        Assert.Same(landing, flight.HiddenRow);
        Assert.Equal(0, landing.Opacity);
        Assert.True(view.Frames.IsRunning);
        Assert.True(target.Top < source.Top, "The staged row sits above the row the file left.");

        view.StepUntil(() => flight.Seconds >= ChangesSlideMotion.SlideSeconds / 2);
        Assert.InRange(flight.Ghost.Position.Y, target.Top + Tolerance, source.Top - Tolerance);
        Assert.Equal(0, landing.Opacity);

        view.StepUntil(() => view.Overlay.Flights.Count == 0);
        Assert.Empty(view.Overlay.Children);
        Assert.False(view.Frames.IsRunning);
        Assert.False(view.Overlay.TracksLayout);
        Assert.Equal(DependencyProperty.UnsetValue, landing.ReadLocalValue(UIElement.OpacityProperty));
        Assert.Empty(view.HiddenRows());
    });

    [Fact]
    public Task The_ghost_arrives_exactly_on_the_new_row_before_it_hands_over() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));

        await MoveAsync(host, view, "Staged|b.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("b.txt"), ChangesEntries.Unstaged("a.txt"));
        ChangesSlideFlight flight = Assert.Single(view.Overlay.Flights);
        Rect target = ChangesSlideRows.BoundsIn(view.RowOf(ChangesGroupKind.Staged, "b.txt"), view.Overlay);
        flight.Ghost.Apply(ChangesSlideMotion.PoseAt(flight.Track!.Value, ChangesSlideMotion.SlideSeconds));

        Assert.Equal(target.Top, flight.Ghost.Position.Y, Tolerance);
        Assert.Equal(target.Left, flight.Ghost.Position.X, Tolerance);
    });

    [Fact]
    public Task Unstaging_slides_the_row_down_into_the_unstaged_group() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("a.txt"), ChangesEntries.Staged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        Rect source = ChangesSlideRows.BoundsIn(view.RowOf(ChangesGroupKind.Staged, "a.txt"), view.Overlay);

        await MoveAsync(host, view, "Unstaged|a.txt", ChangesEntries.Staged("b.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("c.txt"));

        ChangesSlideFlight flight = Assert.Single(view.Overlay.Flights);
        Assert.Equal(ChangesGroupKind.Unstaged, flight.Move.To.Group);
        Assert.False(flight.Track!.Value.FadesOut);
        Assert.True(flight.Track.Value.End.Y > source.Top);
        Assert.Same(view.RowOf(ChangesGroupKind.Unstaged, "a.txt"), flight.HiddenRow);
    });

    [Fact]
    public Task Leaving_the_page_mid_slide_ends_it_and_shows_the_hidden_row() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        await MoveAsync(host, view, "Staged|b.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("b.txt"), ChangesEntries.Unstaged("a.txt"));
        ChangesSlideFlight flight = Assert.Single(view.Overlay.Flights);
        ListBoxItem landing = flight.HiddenRow!;
        view.StepUntil(() => flight.Seconds >= ChangesSlideMotion.SlideSeconds / 2);

        view.List.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

        Assert.Empty(view.Overlay.Flights);
        Assert.Empty(view.Overlay.Children);
        Assert.False(view.Frames.IsRunning);
        Assert.False(view.Overlay.TracksLayout);
        Assert.Equal(1, landing.Opacity);
        Assert.Empty(view.HiddenRows());
    });

    [Fact]
    public Task A_second_move_mid_slide_ends_the_first_before_its_own_ghosts_start() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        await MoveAsync(host, view, "Staged|c.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("c.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        ChangesSlideFlight first = Assert.Single(view.Overlay.Flights);
        view.StepUntil(() => first.Seconds >= ChangesSlideMotion.SlideSeconds / 2);

        await MoveAsync(host, view, "Staged|b.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("b.txt"), ChangesEntries.Staged("c.txt"), ChangesEntries.Unstaged("a.txt"));

        ChangesSlideFlight second = Assert.Single(view.Overlay.Flights);
        Assert.Equal("b.txt", second.Move.Path);
        Assert.Single(view.Overlay.Children);
        Assert.Null(first.HiddenRow);
        Assert.Equal(1, view.RowOf(ChangesGroupKind.Staged, "c.txt").Opacity);
        Assert.Equal([second.HiddenRow!], view.HiddenRows());

        view.StepUntil(() => view.Overlay.Flights.Count == 0);
        Assert.Empty(view.HiddenRows());
        Assert.Empty(view.Overlay.Children);
    });

    [Fact]
    public Task Staging_some_hunks_of_a_file_slides_nothing() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));

        await MoveAsync(host, view, "Staged|a.txt", ChangesEntries.Both("a.txt"), ChangesEntries.Unstaged("b.txt"));

        Assert.Empty(view.Overlay.Flights);
        Assert.Empty(view.Overlay.Children);
        Assert.False(view.Frames.IsRunning);
        Assert.Empty(view.HiddenRows());
    });

    [Fact]
    public Task With_animations_off_the_row_simply_appears() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"));
        MotionScope.SetAnimationsOn(view.List, false);

        await MoveAsync(host, view, "Staged|a.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("a.txt"));
        await LayOutAsync(view.List);

        Assert.Empty(view.Overlay.Flights);
        Assert.False(view.Frames.IsRunning);
        Assert.Equal(1, view.RowOf(ChangesGroupKind.Staged, "a.txt").Opacity);
    });

    [Fact]
    public Task A_row_that_lands_out_of_sight_fades_toward_the_nearer_edge_and_the_list_scrolls_no_more_than_without_the_slide() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        using var stillHost = new ChangesTestHost();
        StatusEntry[] unstaged = ManyUnstaged();
        Opened view = await OpenAsync(host, [ChangesEntries.Staged("s.txt"), .. unstaged]);
        Opened still = await OpenAsync(stillHost, [ChangesEntries.Staged("s.txt"), .. unstaged]);
        MotionScope.SetAnimationsOn(still.List, false);
        view.Scroller.ScrollToVerticalOffset(MiddleOffset);
        still.Scroller.ScrollToVerticalOffset(MiddleOffset);
        await LayOutAsync(view.List);
        await LayOutAsync(still.List);
        string moved = FileOf(view.List.VisibleRows(new StashTossRequest(StashTossScope.Unstaged, []), 1)[0]).Path;
        StatusEntry[] after = [ChangesEntries.Staged("s.txt"), ChangesEntries.Staged(moved), .. unstaged.Where(entry => entry.Path != moved)];

        await MoveAsync(host, view, $"Staged|{moved}", after);
        await MoveAsync(stillHost, still, $"Staged|{moved}", after);
        await LayOutAsync(still.List);

        ChangesSlideFlight flight = Assert.Single(view.Overlay.Flights);
        Rect viewport = ChangesSlideRows.ViewportIn(view.Rows, view.Overlay)!.Value;
        Assert.True(flight.Track!.Value.FadesOut);
        Assert.Equal(viewport.Top - flight.Ghost.Bounds.Height, flight.Track.Value.End.Y, Tolerance);
        Assert.Null(flight.HiddenRow);
        Assert.Equal(still.Scroller.VerticalOffset, view.Scroller.VerticalOffset, Tolerance);

        view.StepUntil(() => view.Overlay.Flights.Count == 0);
        Assert.Equal(still.Scroller.VerticalOffset, view.Scroller.VerticalOffset, Tolerance);
        Assert.Empty(view.HiddenRows());
    });

    [Fact]
    public Task A_row_that_is_scrolled_away_when_its_file_moves_has_no_ghost() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        StatusEntry[] unstaged = ManyUnstaged();
        Opened view = await OpenAsync(host, [ChangesEntries.Staged("s.txt"), .. unstaged]);
        view.Scroller.ScrollToBottom();
        await LayOutAsync(view.List);
        string first = unstaged[0].Path;

        await MoveAsync(host, view, $"Staged|{first}", [ChangesEntries.Staged("s.txt"), ChangesEntries.Staged(first), .. unstaged[1..]]);

        Assert.Empty(view.Overlay.Flights);
        Assert.Empty(view.HiddenRows());
    });

    [Fact]
    public Task Scrolling_mid_slide_gives_back_a_row_that_leaves_sight_so_no_recycled_row_stays_hidden() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        StatusEntry[] unstaged = ManyUnstaged();
        Opened view = await OpenAsync(host, [ChangesEntries.Staged("s.txt"), .. unstaged]);
        string moved = unstaged[1].Path;
        await MoveAsync(host, view, $"Staged|{moved}", [ChangesEntries.Staged("s.txt"), ChangesEntries.Staged(moved), unstaged[0], .. unstaged[2..]]);
        ChangesSlideFlight flight = Assert.Single(view.Overlay.Flights);
        Assert.NotNull(flight.HiddenRow);

        view.Scroller.ScrollToBottom();
        await LayOutAsync(view.List);

        Assert.Null(flight.HiddenRow);
        Assert.True(flight.Track!.Value.FadesOut);
        Assert.Empty(view.HiddenRows());
        view.StepUntil(() => view.Overlay.Flights.Count == 0);
        Assert.Empty(view.HiddenRows());
    });

    [Fact]
    public Task Stage_all_of_many_files_resets_the_list_and_still_slides_the_capped_number_of_visible_rows() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        StatusEntry[] unstaged = [.. Enumerable.Range(0, StageAllFiles).Select(index => ChangesEntries.Unstaged($"src/file{index:000}.cs"))];
        Opened view = await OpenAsync(host, unstaged);
        int resets = 0;
        view.Model.Items.CollectionChanged += (_, e) => resets += e.Action == NotifyCollectionChangedAction.Reset ? 1 : 0;

        await MoveAsync(host, view, "Staged|src/file000.cs", [.. unstaged.Select(entry => ChangesEntries.Staged(entry.Path))]);

        Assert.Equal(1, resets);
        Assert.Equal(ChangesSlideMotion.MaxRows, view.Overlay.Flights.Count);
        Assert.All(view.Overlay.Flights, flight => Assert.Equal(ChangesGroupKind.Staged, flight.Move.To.Group));
        Assert.Equal(view.Overlay.Flights.Count, view.HiddenRows().Distinct().Count());

        view.StepUntil(() => view.Overlay.Flights.Count == 0);
        Assert.Empty(view.HiddenRows());
        Assert.Empty(view.Overlay.Children);
    });

    [Fact]
    public Task The_selection_that_follows_a_staged_file_is_on_its_new_row_after_the_slide() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        view.Model.SelectItem(view.Model.Items.OfType<ChangesFileItem>().Single(file => file.Path == "b.txt"), false, false);

        await MoveAsync(host, view, "Staged|b.txt", ChangesEntries.Staged("b.txt"), ChangesEntries.Unstaged("a.txt"));
        view.StepUntil(() => view.Overlay.Flights.Count == 0);

        ListBoxItem row = view.RowOf(ChangesGroupKind.Staged, "b.txt");
        Assert.Equal("Staged|b.txt", view.Model.Selection.Primary?.Key);
        Assert.True(row.IsSelected);
        Assert.Same(view.Model.Selection.Primary, view.Rows.SelectedItem);
        Assert.Equal(1, row.Opacity);
    });

    [Fact]
    public Task A_fault_of_a_slide_handler_is_reported_and_neither_stops_the_refresh_nor_the_other_handlers() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"));
        var fault = new InvalidOperationException("The handler broke.");
        view.Model.Slide.Leaving += (_, _) => throw fault;

        await MoveAsync(host, view, "Staged|a.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("a.txt"));

        Assert.Same(fault, Assert.Single(host.SlideFaults.Reported));
        Assert.Single(view.Overlay.Flights);
    });

    [Fact]
    public Task A_fault_inside_the_slide_is_reported_and_leaves_no_ghost_and_no_hidden_row() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"));
        var frames = new ChangesSlideBrokenFrames();
        view.Overlay.Attach(view.Model.Slide, view.Rows, frames);

        await MoveAsync(host, view, "Staged|a.txt", ChangesEntries.Staged("s.txt"), ChangesEntries.Staged("a.txt"));

        Assert.IsType<InvalidOperationException>(Assert.Single(host.SlideFaults.Reported));
        Assert.Empty(view.Overlay.Flights);
        Assert.Empty(view.Overlay.Children);
        Assert.False(view.Overlay.TracksLayout);
        Assert.Empty(view.HiddenRows());
        Assert.Contains(view.Model.Items, item => item is ChangesFileItem { Key: "Staged|a.txt" });
    });

    [Fact]
    public Task The_stash_toss_still_gets_the_rows_of_the_list_while_it_has_a_slide_overlay() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        Opened view = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("a.txt"));

        IReadOnlyList<StashTossSourceRow> rows = view.List.VisibleRows(new StashTossRequest(StashTossScope.All, []), StashTossMotion.MaxRows);

        Assert.Equal(2, rows.Count);
        Assert.False(view.Overlay.IsHitTestVisible);
        Assert.False(view.Overlay.Focusable);
    });

    private static ChangesFileItem FileOf(StashTossSourceRow row)
    {
        return (ChangesFileItem)((ListBoxItem)row.Element).DataContext;
    }

    private static StatusEntry[] ManyUnstaged()
    {
        return [.. Enumerable.Range(0, ManyFiles).Select(index => ChangesEntries.Unstaged($"src/file{index:00}.cs"))];
    }

    private static async Task<Opened> OpenAsync(ChangesTestHost host, params StatusEntry[] entries)
    {
        host.Status.Status = ChangesEntries.Status("main", entries);
        ChangesViewModel model = host.CreateViewModel();
        await model.ActivateAsync(null, CancellationToken.None);
        var list = new ChangesFileList { DataContext = model };
        await LayOutAsync(list);
        var view = new Opened(list, model, (ChangesSlideOverlay)list.FindName("SlideHost"), (ListBox)list.FindName("FileList"), new StashTossManualFrames());
        view.Overlay.Attach(model.Slide, view.Rows, view.Frames);
        return view;
    }

    private static async Task MoveAsync(ChangesTestHost host, Opened view, string arrivedKey, params StatusEntry[] entries)
    {
        host.Status.Status = ChangesEntries.Status("main", entries);
        host.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        DateTime deadline = DateTime.UtcNow + WaitLimit;

        // The list takes a refresh in one go, so the row that arrives marks the whole refresh as applied.
        while (!view.Model.Items.Any(item => item is ChangesFileItem file && file.Key == arrivedKey))
        {
            Assert.True(DateTime.UtcNow < deadline, "The refresh did not reach the list in time.");
            await Task.Delay(10);
        }
    }

    private static async Task LayOutAsync(FrameworkElement list)
    {
        list.Measure(new Size(ListWidth, ListHeight));
        list.Arrange(new Rect(0, 0, ListWidth, ListHeight));
        list.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        list.UpdateLayout();
    }

    /// <summary>A laid-out list with its overlay on frames the test steps by hand.</summary>
    private sealed record Opened(ChangesFileList List, ChangesViewModel Model, ChangesSlideOverlay Overlay, ListBox Rows, StashTossManualFrames Frames)
    {
        public ScrollViewer Scroller => StashTossTreeSearch.Find<ScrollViewer>(Rows)!;

        public ListBoxItem RowOf(ChangesGroupKind group, string path)
        {
            ChangesFileItem file = Model.Items.OfType<ChangesFileItem>().Single(item => item.Group == group && item.Path == path);
            return Assert.IsType<ListBoxItem>(Rows.ItemContainerGenerator.ContainerFromItem(file));
        }

        /// <summary>Every row of the list that has an opacity of its own, which only the slide ever gives.</summary>
        public List<ListBoxItem> HiddenRows()
        {
            VirtualizingPanel panel = StashTossTreeSearch.Find<VirtualizingPanel>(Rows)!;
            var hidden = new List<ListBoxItem>();

            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(panel); index++)
            {
                if (VisualTreeHelper.GetChild(panel, index) is ListBoxItem row && row.ReadLocalValue(UIElement.OpacityProperty) != DependencyProperty.UnsetValue)
                {
                    hidden.Add(row);
                }
            }

            return hidden;
        }

        public void StepUntil(Func<bool> done)
        {
            for (double time = 0; time < LimitSeconds && !done(); time += Frame)
            {
                Frames.Step(Frame);
            }

            Assert.True(done(), "The slide did not reach the state the test waits for.");
        }
    }
}

/// <summary>Frames that cannot start, as a broken rendering pass would.</summary>
internal sealed class ChangesSlideBrokenFrames : IStashTossFrames
{
    public bool IsRunning => false;

    public void Start(Action<TimeSpan> onFrame)
    {
        throw new InvalidOperationException("The frames could not start.");
    }

    public void Stop()
    {
    }
}
