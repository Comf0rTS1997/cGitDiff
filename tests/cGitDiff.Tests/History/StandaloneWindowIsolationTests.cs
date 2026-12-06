using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Compare;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.History;

/// <summary>A real shell window with its History page and real standalone windows of the same worktree, never shown: what is done in a Diff View pop-out or a Compare window must leave the main window as it was.</summary>
[Collection(WpfCollection.Name)]
public sealed class StandaloneWindowIsolationTests
{
    private const double MainWidth = 1280;
    private const double MainHeight = 800;
    private const double PopoutWidth = 980;
    private const double PopoutHeight = 620;
    private const double CompareWidth = 1200;
    private const double CompareHeight = 760;
    private const string PopoutCommitMessage = "second";
    private const string BlameHeader = "Blame";
    private const string BlameThisFileHeader = "Blame this file";
    private const string FileHistoryHeader = "File history";
    private const string BisectHeader = "Bisect";
    private const string BisectFromHereHeader = "Bisect from here";
    private const string CopyShaHeader = "Copy SHA";
    private const int CompareCommitRowIndex = 1;
    private const int CompareFirstFileRowIndex = 5;
    private const int CompareSecondFileRowIndex = 6;

    private readonly WpfAppFixture wpf;

    public StandaloneWindowIsolationTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    /// <summary>Everything the main window shows that a pop-out must not change.</summary>
    private sealed record MainWindowState(
        WorkspacePageKey? PageKey,
        IWorkspacePageViewModel? Page,
        int SelectedCommit,
        int ComparedCommit,
        bool DetailsOpen,
        GitObjectId DetailsCommit,
        string? DetailsFile,
        int ListedFile,
        DiffLocation? DiffTarget);

    private sealed class World : IDisposable
    {
        private readonly TempRepo repo = TempRepo.Init();
        private readonly AppTestComposition app;
        private readonly List<Window> shown = [];

        public World()
        {
            repo.CommitFile("a.txt", "one\n", "first");
            File.WriteAllText(Path.Combine(repo.Path, "b.txt"), "two\n");
            File.WriteAllText(Path.Combine(repo.Path, "c.txt"), "three\n");
            repo.Git("add", "b.txt", "c.txt");
            repo.Git("commit", "-m", PopoutCommitMessage);
            Toasts = new FakeToastService();
            Clipboard = new FakeClipboard();
            app = new AppTestComposition(services =>
            {
                services.AddScoped<IDialogService>(_ => new FakeDialogService());
                services.AddSingleton<IToastService>(Toasts);
                services.AddSingleton<IPlatformClipboardService>(Clipboard);
                services.AddSingleton(provider => new WindowingService(provider, provider.GetRequiredService<RepoLocator>(), provider.GetRequiredService<WindowingPlacementKeeper>(), Record));
            });
        }

        public FakeToastService Toasts { get; }

        public FakeClipboard Clipboard { get; }

        public IReadOnlyList<Window> Windows => shown;

        public HistoryViewModel Page { get; private set; } = null!;

        public IWorkspaceNavigator Navigator { get; private set; } = null!;

        public HistoryPage MainView { get; private set; } = null!;

        public HistoryCommitWindow Popout { get; private set; } = null!;

        public FrameworkElement PopoutRoot { get; private set; } = null!;

        public CompareWindow Compare { get; private set; } = null!;

        public FrameworkElement CompareRoot { get; private set; } = null!;

        public CompareViewModel CompareModel => (CompareViewModel)Compare.DataContext;

        public ListBox CompareList => (ListBox)Compare.FindName("RowsList");

        public HistoryDetailsPane CompareCommitPane => FindAll<HistoryDetailsPane>(CompareRoot).Single();

        public ICommand CompareBack => ((ICommandSource)Compare.FindName("BackButton")).Command!;

        public HistoryDetailsViewModel PopoutDetails => (HistoryDetailsViewModel)Popout.DataContext;

        public ListBox MainFiles => (ListBox)FindAll<HistoryDetailsPane>(MainView).Single().FindName("FilesList");

        public ListBox PopoutFiles => (ListBox)FindAll<HistoryDetailsPane>(PopoutRoot).Single().FindName("FilesList");

        public async Task OpenAsync()
        {
            RepoContext context = await app.Provider.GetRequiredService<RepoLocator>().OpenAsync(repo.Path, CancellationToken.None);
            var windows = app.Provider.GetRequiredService<WindowingService>();
            Assert.True(await windows.OpenShellAsync(repo.Path));
            Navigator = windows.Shells.Single().ViewModel.Navigator;
            await Navigator.NavigateAsync(WorkspacePageKeys.History, null);
            Page = (HistoryViewModel)Navigator.CurrentPage!;
            await HistoryTestHost.WaitUntilAsync(() => Page.Rows.Count > 0 && !Page.IsLoading);
            Page.SelectRow((HistoryRowViewModel)Page.Rows[0]!);
            await HistoryTestHost.WaitUntilAsync(() => Page.Details.Files.Count > 1 && !Page.Details.IsLoading);

            MainView = new HistoryPage { DataContext = Page };
            Layout(MainView, MainWidth, MainHeight);

            Page.Details.OpenInWindowCommand.Execute(null);
            Popout = shown.OfType<HistoryCommitWindow>().Single();
            await HistoryTestHost.WaitUntilAsync(() => PopoutDetails.Files.Count > 1 && !PopoutDetails.IsLoading);
            Popout.ApplyTemplate();
            PopoutRoot = (FrameworkElement)VisualTreeHelper.GetChild(Popout, 0);
            Layout(PopoutRoot, PopoutWidth, PopoutHeight);
            Assert.Equal(context, PopoutDetails.Repo);
        }

        /// <summary>Opens a Compare window over the pop-out's commit and its parent, which lists the commit and the two files it changed.</summary>
        public async Task OpenCompareAsync()
        {
            HistoryDetailsViewModel details = PopoutDetails;
            await details.ShowComparisonAsync(details.Repo!, details.Parents.Single().Id, details.CommitId);
            await details.OpenInCompareCommand.ExecuteAsync(null);
            Compare = shown.OfType<CompareWindow>().Single();
            await HistoryTestHost.WaitUntilAsync(() => !CompareModel.IsLoading && CompareModel.Files.Count == 2 && CompareModel.RightCommits.Count == 1 && CompareModel.Diff.Source is not null);
            Compare.ApplyTemplate();
            CompareRoot = (FrameworkElement)VisualTreeHelper.GetChild(Compare, 0);
            Layout(CompareRoot, CompareWidth, CompareHeight);
        }

        /// <summary>The main window moves to the older commit, so a Compare click on the newer one would show in it if it leaked.</summary>
        public async Task MoveMainToTheOlderCommitAsync()
        {
            Page.SelectRow((HistoryRowViewModel)Page.Rows[1]!);
            await HistoryTestHost.WaitUntilAsync(() => Page.Details.CommitId == ((HistoryRowViewModel)Page.Rows[1]!).Id && !Page.Details.IsLoading && Page.Details.Files.Count > 0);
            Layout(MainView, MainWidth, MainHeight);
        }

        public MainWindowState Snapshot()
        {
            return new MainWindowState(
                Navigator.CurrentKey,
                Navigator.CurrentPage,
                Page.SelectedCommit,
                Page.ComparedCommit,
                Page.IsDetailsOpen,
                Page.Details.CommitId,
                Page.Details.SelectedFile?.Path,
                MainFiles.SelectedIndex,
                Page.Details.Diff.Location);
        }

        /// <summary>Waits until no window of the world is loading anything, then lays every window out again.</summary>
        public async Task SettleAsync()
        {
            await HistoryTestHost.WaitUntilAsync(IsIdle);
            Layout(MainView, MainWidth, MainHeight);
            Layout(PopoutRoot, PopoutWidth, PopoutHeight);

            if (Compare is not null)
            {
                Layout(CompareRoot, CompareWidth, CompareHeight);
            }
        }

        /// <summary>Waits for the commit pane of the Compare window to show the commit with its files and a loaded diff.</summary>
        public Task CommitPaneLoadedAsync(GitObjectId commit)
        {
            return HistoryTestHost.WaitUntilAsync(() => CompareModel.IsShowingCommit
                && CompareModel.Commit.CommitId == commit
                && !CompareModel.Commit.IsLoading
                && CompareModel.Commit.Files.Count > 0
                && CompareModel.Commit.Diff.Source is not null
                && !CompareModel.Commit.Diff.IsLoading);
        }

        public void Dispose()
        {
            foreach (Window window in shown.ToList())
            {
                window.Close();
            }

            app.Dispose();
            repo.Dispose();
        }

        private static bool IsBusy(HistoryDetailsViewModel details)
        {
            return details.IsLoading || details.Diff.IsLoading;
        }

        private bool IsIdle()
        {
            bool mainBusy = Navigator.CurrentPage is HistoryViewModel current && (current.IsLoading || IsBusy(current.Details));
            bool compareBusy = shown.OfType<CompareWindow>().Select(window => (CompareViewModel)window.DataContext).Any(model => model.IsLoading || model.Diff.IsLoading || IsBusy(model.Commit));
            return !mainBusy && !IsBusy(PopoutDetails) && !compareBusy;
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
        }

        private void Record(Window window)
        {
            if (!shown.Contains(window))
            {
                shown.Add(window);
            }
        }
    }

    private Task Run(Func<World, Task> body) => wpf.RunAsync(async () =>
    {
        using var world = new World();
        await world.OpenAsync();
        await body(world);
    });

    private static IEnumerable<T> FindAll<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static MenuItemModel ItemNamed(IEnumerable<MenuItemModel> items, string header) => items.Single(item => item.Header.StartsWith(header, StringComparison.Ordinal));

    [Fact]
    public Task Picking_a_file_in_the_pop_out_list_changes_the_pop_out_only() => Run(async world =>
    {
        MainWindowState before = world.Snapshot();
        string mainFile = before.DetailsFile!;

        world.PopoutFiles.SelectedItem = world.PopoutDetails.Files[1];
        await world.SettleAsync();

        Assert.Equal(world.PopoutDetails.Files[1].Path, world.PopoutDetails.SelectedFile!.Path);
        Assert.NotEqual(mainFile, world.PopoutDetails.SelectedFile.Path);
        Assert.Equal(world.PopoutDetails.SelectedFile.Path, world.PopoutDetails.Diff.Location!.Path);
        Assert.Equal(before, world.Snapshot());
    });

    [Fact]
    public Task Moving_the_selection_through_the_pop_out_list_one_file_after_another_changes_the_pop_out_only() => Run(async world =>
    {
        MainWindowState before = world.Snapshot();
        world.PopoutFiles.SelectedItem = world.PopoutDetails.Files[0];
        await world.SettleAsync();

        foreach (int index in new[] { 1, 0, 1 })
        {
            world.PopoutFiles.SelectedItem = world.PopoutDetails.Files[index];
            await world.SettleAsync();
            Assert.Equal(world.PopoutDetails.Files[index].Path, world.PopoutDetails.Diff.Location!.Path);
        }

        Assert.Equal(before, world.Snapshot());
    });

    [Fact]
    public Task A_parent_link_in_the_pop_out_shows_that_commit_in_the_pop_out_only() => Run(async world =>
    {
        MainWindowState before = world.Snapshot();
        var parent = world.PopoutDetails.Parents.Single();

        await world.PopoutDetails.ShowParentCommand.ExecuteAsync(parent);
        await world.SettleAsync();

        Assert.Equal(parent.Id, world.PopoutDetails.CommitId);
        Assert.Equal(before, world.Snapshot());
    });

    [Fact]
    public Task Copying_the_id_in_the_pop_out_leaves_the_main_window_alone() => Run(async world =>
    {
        MainWindowState before = world.Snapshot();

        world.PopoutDetails.CopyShaCommand.Execute(null);
        await world.SettleAsync();

        Assert.Single(world.Clipboard.Copied);
        Assert.Equal(before, world.Snapshot());
    });

    private static void AssertLacks(IEnumerable<MenuItemModel> items, params string[] headers)
    {
        foreach (string header in headers)
        {
            Assert.DoesNotContain(items, item => item.Header.StartsWith(header, StringComparison.Ordinal));
        }
    }

    [Fact]
    public Task The_file_menu_of_the_pop_out_does_not_offer_the_pages_of_the_main_window() => Run(world =>
    {
        IReadOnlyList<MenuItemModel> popout = world.PopoutDetails.BuildFileMenu(world.PopoutDetails.Files[0]);
        IReadOnlyList<MenuItemModel> main = world.Page.Details.BuildFileMenu(world.Page.Details.Files[0]);

        AssertLacks(popout, BlameHeader, FileHistoryHeader);
        Assert.True(ItemNamed(main, BlameHeader).IsEnabled);
        Assert.True(ItemNamed(main, FileHistoryHeader).IsEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_diff_menu_of_the_pop_out_does_not_offer_the_pages_of_the_main_window() => Run(async world =>
    {
        await HistoryTestHost.WaitUntilAsync(() => world.PopoutDetails.Diff.Source is not null && world.Page.Details.Diff.Source is not null);

        IReadOnlyList<MenuItemModel> popout = world.PopoutDetails.Diff.BuildMoreMenu();
        IReadOnlyList<MenuItemModel> main = world.Page.Details.Diff.BuildMoreMenu();

        AssertLacks(popout, BlameThisFileHeader, FileHistoryHeader);
        Assert.True(ItemNamed(main, BlameThisFileHeader).IsEnabled);
        Assert.True(ItemNamed(main, FileHistoryHeader).IsEnabled);
        Assert.NotEmpty(popout);
    });

    [Fact]
    public Task The_commit_menu_of_the_pop_out_does_not_offer_bisect_and_keeps_the_rest() => Run(async world =>
    {
        await world.PopoutDetails.ShowParentCommand.ExecuteAsync(world.PopoutDetails.Parents.Single());
        await world.MoveMainToTheOlderCommitAsync();
        await HistoryTestHost.WaitUntilAsync(() => world.PopoutDetails.CommitId == world.Page.Details.CommitId && !world.PopoutDetails.IsLoading);

        IReadOnlyList<MenuItemModel> popout = world.PopoutDetails.BuildMoreMenu();
        IReadOnlyList<MenuItemModel> main = world.Page.Details.BuildMoreMenu();

        AssertLacks(popout, BisectHeader);
        Assert.Contains(popout, item => item.Header == CopyShaHeader);
        Assert.True(ItemNamed(main, BisectFromHereHeader).IsEnabled);
    });

    [Fact]
    public Task The_main_window_keeps_its_page_items() => Run(world =>
    {
        IReadOnlyList<MenuItemModel> menu = world.Page.Details.BuildFileMenu(world.Page.Details.Files[0]);

        Assert.True(ItemNamed(menu, BlameHeader).IsEnabled);
        Assert.True(ItemNamed(menu, FileHistoryHeader).IsEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_comparison_in_the_pop_out_and_its_compare_button_leave_the_main_window_alone() => Run(async world =>
    {
        MainWindowState before = world.Snapshot();
        var details = world.PopoutDetails;
        GitObjectId to = details.CommitId;
        GitObjectId from = details.Parents.Single().Id;

        await details.ShowComparisonAsync(details.Repo!, from, to);
        await world.SettleAsync();
        Assert.True(details.IsComparison);
        Assert.False(details.CanClearComparison);
        Assert.Equal(before, world.Snapshot());

        await details.OpenInCompareCommand.ExecuteAsync(null);
        await world.SettleAsync();

        Assert.Single(world.Windows.OfType<cGitDiff.Compare.CompareWindow>());
        Assert.Equal(before, world.Snapshot());
    });

    [Fact]
    public Task The_pop_out_band_has_no_buttons_that_act_on_the_main_window() => Run(world =>
    {
        var pane = FindAll<HistoryDetailsPane>(world.PopoutRoot).Single();

        Assert.Equal(Visibility.Collapsed, ((UIElement)pane.FindName("CloseButton")).Visibility);
        Assert.False(world.PopoutDetails.CanOpenInWindow);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Clicking_a_commit_row_in_the_compare_window_shows_its_files_and_diff_in_that_window_and_leaves_the_main_window_alone() => Run(async world =>
    {
        await world.OpenCompareAsync();
        await world.MoveMainToTheOlderCommitAsync();
        MainWindowState before = world.Snapshot();
        int windows = world.Windows.Count;
        GitObjectId commit = world.CompareModel.RightCommits.Single().Id;

        world.CompareList.SelectedIndex = CompareCommitRowIndex;
        await world.CommitPaneLoadedAsync(commit);
        await world.SettleAsync();

        CompareViewModel model = world.CompareModel;
        Assert.True(model.IsShowingCommit);
        Assert.Equal(commit, model.Commit.CommitId);
        Assert.Equal(["b.txt", "c.txt"], model.Commit.Files.Select(file => file.Path));
        Assert.Equal(model.Commit.Files[0].Path, model.Commit.Diff.Location!.Path);
        Assert.Equal(Visibility.Visible, ((UIElement)world.Compare.FindName("CommitView")).Visibility);
        Assert.Equal(model.Commit.FileTree.Rows.Count, ((ListBox)world.CompareCommitPane.FindName("FilesList")).Items.Count);
        Assert.Contains(FindAll<TextBlock>(world.CompareRoot), text => text.Text == model.CommitHeaderText && text.Text.EndsWith(PopoutCommitMessage, StringComparison.Ordinal));
        Assert.Equal(Visibility.Collapsed, ((UIElement)world.CompareCommitPane.FindName("TitleBand")).Visibility);
        Assert.Equal(before, world.Snapshot());
        Assert.Equal(windows, world.Windows.Count);
        Assert.Empty(world.Toasts.Toasts);
    });

    [Fact]
    public Task Moving_through_the_compare_list_one_row_after_another_behaves_like_clicking_and_never_reaches_the_main_window() => Run(async world =>
    {
        await world.OpenCompareAsync();
        await world.MoveMainToTheOlderCommitAsync();
        MainWindowState before = world.Snapshot();

        foreach ((int index, bool commit) in new[] { (CompareCommitRowIndex, true), (CompareSecondFileRowIndex, false), (CompareCommitRowIndex, true), (CompareFirstFileRowIndex, false) })
        {
            world.CompareList.SelectedIndex = index;

            if (commit)
            {
                await world.CommitPaneLoadedAsync(world.CompareModel.RightCommits.Single().Id);
            }

            await world.SettleAsync();

            Assert.Equal(commit, world.CompareModel.IsShowingCommit);
            Assert.Equal(commit ? Visibility.Visible : Visibility.Collapsed, ((UIElement)world.Compare.FindName("CommitView")).Visibility);
            Assert.Equal(before, world.Snapshot());
        }
    });

    [Fact]
    public Task The_way_back_of_the_compare_window_shows_the_comparison_again_and_leaves_the_main_window_alone() => Run(async world =>
    {
        await world.OpenCompareAsync();
        await world.MoveMainToTheOlderCommitAsync();
        MainWindowState before = world.Snapshot();
        CompareFileRow file = world.CompareModel.Files[0];
        world.CompareList.SelectedIndex = CompareCommitRowIndex;
        await world.CommitPaneLoadedAsync(world.CompareModel.RightCommits.Single().Id);

        world.CompareBack.Execute(null);
        await world.SettleAsync();

        Assert.False(world.CompareModel.IsShowingCommit);
        Assert.Same(file, world.CompareModel.SelectedRow);
        Assert.Equal(Visibility.Collapsed, ((UIElement)world.Compare.FindName("CommitView")).Visibility);
        Assert.Equal(before, world.Snapshot());
    });

    [Fact]
    public Task The_menus_of_the_compare_window_do_not_offer_the_pages_of_the_main_window() => Run(async world =>
    {
        await world.OpenCompareAsync();
        CompareViewModel model = world.CompareModel;
        world.CompareList.SelectedIndex = CompareCommitRowIndex;
        await model.LastCommitLoad;
        await HistoryTestHost.WaitUntilAsync(() => model.Commit.Diff.Source is not null && !model.Commit.Diff.IsLoading);
        await model.Commit.ShowParentCommand.ExecuteAsync(model.Commit.Parents.Single());
        await HistoryTestHost.WaitUntilAsync(() => model.Commit.Files.Count > 0 && !model.Commit.IsLoading && model.Commit.Diff.Source is not null);

        AssertLacks(model.BuildFileMenu(model.Files[0]), BlameHeader, FileHistoryHeader);
        AssertLacks(model.Commit.BuildFileMenu(model.Commit.Files[0]), BlameHeader, FileHistoryHeader);
        AssertLacks(model.Commit.Diff.BuildMoreMenu(), BlameThisFileHeader, FileHistoryHeader);
        AssertLacks(model.Diff.BuildMoreMenu(), BlameThisFileHeader, FileHistoryHeader);
        IReadOnlyList<MenuItemModel> commitMenu = model.Commit.BuildMoreMenu();
        AssertLacks(commitMenu, BisectHeader);
        Assert.Contains(commitMenu, item => item.Header == CopyShaHeader);
    });
}
