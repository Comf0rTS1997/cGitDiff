using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Changes;
using cGitDiff.Core.Lfs;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Changes;

/// <summary>Builds the real Changes views over a real view model, lays them out unshown and fails on any binding or resource error.</summary>
[Collection(WpfCollection.Name)]
public sealed class ChangesViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;
    private const int LargeStatusSize = 20_000;
    private const int MostRealizedRows = 120;

    private readonly WpfAppFixture wpf;

    public ChangesViewTests(WpfAppFixture wpf)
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
    public Task Shows_every_row_kind_the_commit_box_and_the_diff_without_errors(ThemePreference theme) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new ChangesAppComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(theme);
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status(
            "feature/x",
            ChangesEntries.Conflicted("conflict.txt"),
            ChangesEntries.Staged("src/staged.cs"),
            ChangesEntries.Renamed("renamed.cs", "old name.cs"),
            ChangesEntries.Both("src/both.cs"),
            ChangesEntries.Untracked("notes.md"),
            ChangesEntries.Unstaged("art/big.psd"));
        host.Lfs.Marks["art/big.psd"] = new LfsMark(true, "someone", false);
        host.Lfs.Marks["src/both.cs"] = new LfsMark(true, "me", true);
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        await vm.PendingMarks;

        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        Assert.NotEmpty(Descendants<ListBoxItem>(page));
        Assert.Single(Descendants<ChangesCommitBox>(page));
        Assert.Single(Descendants<DiffView>(page));
    });

    [Fact]
    public Task Shows_the_tree_layout_without_errors() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Unstaged("src/a/one.cs"), ChangesEntries.Unstaged("src/b/two.cs"), ChangesEntries.Staged("top.txt"));
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        vm.ShowTreeCommand.Execute(null);

        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        Assert.True(vm.Items.OfType<ChangesFolderItem>().Any());
    });

    [Fact]
    public Task Shows_the_clean_state_and_the_conflict_card_without_errors() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ChangesTestHost();
        ChangesViewModel clean = host.CreateViewModel();
        await clean.ActivateAsync(null, CancellationToken.None);
        var cleanPage = new ChangesPage { DataContext = clean };
        await LayOutAsync(cleanPage);
        Assert.True(clean.IsClean);

        host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Conflicted("c.txt"));
        ChangesViewModel conflicted = host.CreateViewModel();
        await conflicted.ActivateAsync(null, CancellationToken.None);
        var conflictPage = new ChangesPage { DataContext = conflicted };
        await LayOutAsync(conflictPage);

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
        Assert.True(conflicted.PrimaryIsConflict);
    });

    [Fact]
    public Task Realizes_only_the_visible_rows_of_a_twenty_thousand_file_status() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ChangesTestHost();
        host.Status.Status = ChangesEntries.Status("main", [.. Enumerable.Range(0, LargeStatusSize).Select(i => ChangesEntries.Unstaged($"dir{i % 100}/file{i}.cs"))]);
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);

        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);

        int realized = Descendants<ListBoxItem>(page).Count();
        Assert.InRange(realized, 1, MostRealizedRows);
        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    [Fact]
    public Task Uses_the_saved_list_width_and_the_default_width_otherwise() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel fresh = host.CreateViewModel();
        await fresh.ActivateAsync(null, CancellationToken.None);
        var defaultPage = new ChangesPage { DataContext = fresh };
        await LayOutAsync(defaultPage);
        double defaultWidth = (double)Application.Current.FindResource("ChangesListDefaultWidth");
        Assert.Equal(defaultWidth, ListColumnWidth(defaultPage));

        host.State.UpdateView(host.State.CurrentKey, view => view with { ListWidth = 421 });
        ChangesViewModel saved = host.CreateViewModel();
        await saved.ActivateAsync(null, CancellationToken.None);
        var savedPage = new ChangesPage { DataContext = saved };
        await LayOutAsync(savedPage);

        Assert.Equal(421, ListColumnWidth(savedPage));
    });

    [Fact]
    public Task A_view_that_is_bound_before_its_view_model_activates_takes_the_saved_width_when_it_loads() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        host.State.UpdateView(host.State.CurrentKey, view => view with { ListWidth = 433 });
        ChangesViewModel vm = host.CreateViewModel();
        var page = new ChangesPage { DataContext = vm };
        await LayOutAsync(page);
        double defaultWidth = (double)Application.Current.FindResource("ChangesListDefaultWidth");
        Assert.Equal(defaultWidth, ListColumnWidth(page));

        await vm.ActivateAsync(null, CancellationToken.None);
        await LayOutAsync(page);

        Assert.Equal(433, ListColumnWidth(page));
    });

    [Fact]
    public Task A_reused_view_follows_each_new_view_model_to_its_own_saved_width() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        string? keyA = host.State.CurrentKey;
        host.State.UpdateView(keyA, view => view with { ListWidth = 451 });
        ChangesViewModel pageA = host.CreateViewModel();
        var reused = new ChangesPage { DataContext = pageA };
        await pageA.ActivateAsync(null, CancellationToken.None);
        await LayOutAsync(reused);
        Assert.Equal(451, ListColumnWidth(reused));

        host.Workspace.Focus(cGitDiff.Tests.App.FakeWorkspace.MakeRepo("changes-second-worktree"));
        string? keyB = host.State.CurrentKey;
        host.State.UpdateView(keyB, view => view with { ListWidth = 372 });
        pageA.Deactivate();
        ChangesViewModel pageB = host.CreateViewModel();
        reused.DataContext = pageB;
        await LayOutAsync(reused);
        await pageB.ActivateAsync(null, CancellationToken.None);
        await LayOutAsync(reused);
        Assert.Equal(372, ListColumnWidth(reused));

        host.Workspace.Focus(cGitDiff.Tests.App.FakeWorkspace.MakeRepo("changes-third-worktree"));
        pageB.Deactivate();
        ChangesViewModel pageC = host.CreateViewModel();
        reused.DataContext = pageC;
        await pageC.ActivateAsync(null, CancellationToken.None);
        await LayOutAsync(reused);

        double defaultWidth = (double)Application.Current.FindResource("ChangesListDefaultWidth");
        Assert.Equal(defaultWidth, ListColumnWidth(reused));
    });

    [Fact]
    public Task Hides_the_file_list_behind_the_disabled_state_in_bisect_mode() => wpf.RunAsync(async () =>
    {
        using var host = new ChangesTestHost();
        ChangesViewModel vm = host.CreateViewModel();
        await vm.ActivateAsync(null, CancellationToken.None);
        var page = new ChangesPage { DataContext = vm };
        host.Gate.SetMode(cGitDiff.AppModes.AppMode.Bisect);
        await LayOutAsync(page);

        Grid root = Assert.IsType<Grid>(page.Content);
        Assert.False(root.IsEnabled);
        Assert.Equal(cGitDiff.AppModes.AppModeGate.BisectDisabledReason, root.ToolTip);
    });

    private static double ListColumnWidth(ChangesPage page)
    {
        Grid root = Assert.IsType<Grid>(page.Content);
        return root.ColumnDefinitions[0].Width.Value;
    }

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

    private static async Task LayOutAsync(UIElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }
}
