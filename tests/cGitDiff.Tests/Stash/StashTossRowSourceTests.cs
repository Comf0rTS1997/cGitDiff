using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using cGitDiff.Changes;
using cGitDiff.Core.Status;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Changes;

namespace cGitDiff.Tests.Stash;

/// <summary>The real Changes list as the source of the rows a stash crumples: which rows it hands out, which part of each shows, in which order, and how many.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossRowSourceTests : IDisposable
{
    private const double ListWidth = 400;
    private const double ListHeight = 500;
    private const double Tolerance = 0.5;
    private const int ManyFiles = 60;
    private const int Cap = 5;
    private const double HiddenMostly = 0.6;
    private const double HiddenPartly = 0.4;

    private readonly WpfAppFixture wpf;

    public StashTossRowSourceTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(FrameworkElement list)
    {
        list.Measure(new Size(ListWidth, ListHeight));
        list.Arrange(new Rect(0, 0, ListWidth, ListHeight));
        list.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        list.UpdateLayout();
    }

    private static async Task<(ChangesFileList List, ChangesViewModel Model)> OpenAsync(ChangesTestHost host, params StatusEntry[] entries)
    {
        host.Status.Status = ChangesEntries.Status("main", entries);
        ChangesViewModel model = host.CreateViewModel();
        await model.ActivateAsync(null, CancellationToken.None);
        var list = new ChangesFileList { DataContext = model };
        await LayOutAsync(list);
        return (list, model);
    }

    private static StatusEntry[] ManyUnstaged()
    {
        return [.. Enumerable.Range(0, ManyFiles).Select(index => ChangesEntries.Unstaged($"src/file{index:00}.cs"))];
    }

    private static ChangesFileItem FileOf(StashTossSourceRow row)
    {
        return (ChangesFileItem)((ListBoxItem)row.Element).DataContext;
    }

    private static string[] Names(IEnumerable<StashTossSourceRow> rows)
    {
        return [.. rows.Select(row => $"{FileOf(row).Group}:{FileOf(row).Path}")];
    }

    private static ScrollViewer ScrollerOf(ChangesFileList list)
    {
        return StashTossTreeSearch.Find<ScrollViewer>((ListBox)list.FindName("FileList"))!;
    }

    private static ScrollContentPresenter ViewportOf(ChangesFileList list)
    {
        return StashTossTreeSearch.Find<ScrollContentPresenter>((ListBox)list.FindName("FileList"))!;
    }

    private static double TopOf(StashTossSourceRow row, ChangesFileList list)
    {
        return row.Element.TransformToAncestor(ViewportOf(list)).Transform(new Point(0, 0)).Y;
    }

    [Fact]
    public Task A_list_that_has_no_layout_has_no_rows_to_give() => wpf.RunAsync(() =>
    {
        var list = new ChangesFileList();

        Assert.Empty(list.VisibleRows(new StashTossRequest(StashTossScope.All, []), StashTossMotion.MaxRows));
    });

    [Fact]
    public Task The_staged_and_unstaged_scopes_give_their_own_groups_and_a_conflict_is_never_given() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        var (list, _) = await OpenAsync(host, ChangesEntries.Conflicted("c.txt"), ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt"), ChangesEntries.Untracked("n.txt"), ChangesEntries.Both("b.txt"));

        string[] staged = Names(list.VisibleRows(new StashTossRequest(StashTossScope.Staged, []), StashTossMotion.MaxRows));
        string[] unstaged = Names(list.VisibleRows(new StashTossRequest(StashTossScope.Unstaged, []), StashTossMotion.MaxRows));
        string[] all = Names(list.VisibleRows(new StashTossRequest(StashTossScope.All, []), StashTossMotion.MaxRows));

        Assert.Equal(["Staged:b.txt", "Staged:s.txt"], staged.Order().ToArray());
        Assert.Equal(["Unstaged:b.txt", "Unstaged:n.txt", "Unstaged:u.txt"], unstaged.Order().ToArray());
        Assert.Equal(5, all.Length);
        Assert.DoesNotContain(all, name => name.Contains("c.txt", StringComparison.Ordinal));
    });

    [Fact]
    public Task A_stash_of_paths_gives_the_rows_of_those_paths_in_each_group_they_appear_in() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        var (list, _) = await OpenAsync(host, ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt"), ChangesEntries.Both("b.txt"));

        string[] rows = Names(list.VisibleRows(new StashTossRequest(StashTossScope.Paths, ["b.txt", "u.txt"]), StashTossMotion.MaxRows));

        Assert.Equal(["Staged:b.txt", "Unstaged:b.txt", "Unstaged:u.txt"], rows.Order().ToArray());
    });

    [Fact]
    public Task Untracked_rows_stay_put_when_the_stash_leaves_untracked_files_alone() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        var (list, _) = await OpenAsync(host, ChangesEntries.Unstaged("tracked.txt"), ChangesEntries.Untracked("new.txt"));

        string[] with = Names(list.VisibleRows(new StashTossRequest(StashTossScope.All, [], true), StashTossMotion.MaxRows));
        string[] without = Names(list.VisibleRows(new StashTossRequest(StashTossScope.All, [], false), StashTossMotion.MaxRows));
        string[] unstagedWithout = Names(list.VisibleRows(new StashTossRequest(StashTossScope.Unstaged, [], false), StashTossMotion.MaxRows));

        Assert.Equal(["Unstaged:new.txt", "Unstaged:tracked.txt"], with.Order().ToArray());
        Assert.Equal(["Unstaged:tracked.txt"], without);
        Assert.Equal(["Unstaged:tracked.txt"], unstagedWithout);
    });

    [Fact]
    public Task In_the_tree_layout_only_the_file_rows_are_given_not_the_folders() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        var (list, model) = await OpenAsync(host, ChangesEntries.Unstaged("src/a/one.cs"), ChangesEntries.Unstaged("src/b/two.cs"), ChangesEntries.Unstaged("top.txt"));
        model.ShowTreeCommand.Execute(null);
        await LayOutAsync(list);

        string[] rows = Names(list.VisibleRows(new StashTossRequest(StashTossScope.All, []), StashTossMotion.MaxRows));

        Assert.True(model.Items.OfType<ChangesFolderItem>().Any(), "The tree layout has folder rows.");
        Assert.Equal(["Unstaged:src/a/one.cs", "Unstaged:src/b/two.cs", "Unstaged:top.txt"], rows.Order().ToArray());
    });

    [Fact]
    public Task The_rows_come_top_to_bottom_and_the_cap_keeps_the_topmost() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        var (list, model) = await OpenAsync(host, ManyUnstaged());

        StashTossSourceRow[] capped = [.. list.VisibleRows(new StashTossRequest(StashTossScope.All, []), Cap)];
        StashTossSourceRow[] uncapped = [.. list.VisibleRows(new StashTossRequest(StashTossScope.All, []), ManyFiles)];
        string[] firstFiles = [.. model.Items.OfType<ChangesFileItem>().Take(Cap).Select(file => $"{file.Group}:{file.Path}")];

        Assert.Equal(Cap, capped.Length);
        Assert.Equal(firstFiles, Names(capped));
        Assert.InRange(uncapped.Length, Cap + 1, ManyFiles - 1);
        Assert.Equal(Names(uncapped.Take(Cap)), Names(capped));
        Assert.Equal(capped.Select(row => TopOf(row, list)).Order(), capped.Select(row => TopOf(row, list)));
    });

    [Fact]
    public Task A_row_less_than_half_visible_is_left_out_and_one_more_than_half_visible_is_given_clipped_to_what_shows() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        var (list, _) = await OpenAsync(host, ManyUnstaged());
        StashTossSourceRow first = list.VisibleRows(new StashTossRequest(StashTossScope.All, []), 1)[0];
        string name = FileOf(first).Path;
        double top = TopOf(first, list);
        double height = first.Element.ActualHeight;
        ScrollViewer scroller = ScrollerOf(list);

        scroller.ScrollToVerticalOffset(top + (height * HiddenMostly));
        await LayOutAsync(list);
        string[] mostlyHidden = Names(list.VisibleRows(new StashTossRequest(StashTossScope.All, []), ManyFiles));

        scroller.ScrollToVerticalOffset(top + (height * HiddenPartly));
        await LayOutAsync(list);
        StashTossSourceRow[] partlyHidden = [.. list.VisibleRows(new StashTossRequest(StashTossScope.All, []), ManyFiles)];
        StashTossSourceRow shown = partlyHidden.Single(row => FileOf(row).Path == name);

        Assert.DoesNotContain($"Unstaged:{name}", mostlyHidden);
        Assert.Equal(height * HiddenPartly, shown.Visible.Top, Tolerance);
        Assert.Equal(height * (1 - HiddenPartly), shown.Visible.Height, Tolerance);
        Assert.Equal(first.Element.ActualWidth, shown.Visible.Width, Tolerance);
    });

    [Fact]
    public Task Rows_that_are_scrolled_away_are_not_given_so_a_stash_of_them_has_no_ball() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        var (list, _) = await OpenAsync(host, ManyUnstaged());
        ScrollerOf(list).ScrollToBottom();
        await LayOutAsync(list);

        StashTossSourceRow[] top = [.. list.VisibleRows(new StashTossRequest(StashTossScope.Paths, ["src/file00.cs"]), StashTossMotion.MaxRows)];
        StashTossSourceRow[] all = [.. list.VisibleRows(new StashTossRequest(StashTossScope.All, []), ManyFiles)];

        Assert.Empty(top);
        Assert.NotEmpty(all);
        Assert.DoesNotContain(all, row => FileOf(row).Path == "src/file00.cs");
        Assert.Contains(all, row => FileOf(row).Path == $"src/file{ManyFiles - 1:00}.cs");
    });
}
