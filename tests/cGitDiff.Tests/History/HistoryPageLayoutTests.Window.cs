using System.Windows;
using System.Windows.Media;
using cGitDiff.History;
using cGitDiff.Windowing;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.History;

public sealed partial class HistoryPageLayoutTests
{
    private const string CommitWindowTitle = "Diff View";

    private static async Task<(HistoryCommitWindow Window, FrameworkElement Root)> ShownCommitWindowAsync(HistoryTestHost host)
    {
        var window = new HistoryCommitWindow(host.Details, host.Dialogs, host.Toasts, host.Workspace, host.Navigator, new WindowingPageAccess());
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        window.ApplyTemplate();
        var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        await LayOutAsync(root);
        return (window, root);
    }

    [Fact]
    public Task The_commit_window_is_titled_Diff_View_in_the_window_and_in_its_title_bar_and_the_band_keeps_the_commit() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        (HistoryCommitWindow window, FrameworkElement root) = await ShownCommitWindowAsync(host);

        Assert.Equal(CommitWindowTitle, window.Title);
        Assert.Equal(CommitWindowTitle, FindAll<TitleBar>(root).Single().Title);
        Assert.Equal("c3", host.Details.Title);
        Assert.Equal("c3", FindAll<System.Windows.Controls.TextBlock>((DependencyObject)FindAll<HistoryDetailsPane>(root).Single().FindName("TitleBand")).First().Text);
        window.Close();
    });

    [Fact]
    public Task The_commit_window_band_has_no_close_button() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        (HistoryCommitWindow window, FrameworkElement root) = await ShownCommitWindowAsync(host);

        var close = (UIElement)FindAll<HistoryDetailsPane>(root).Single().FindName("CloseButton");

        Assert.False(host.Details.CanClose);
        Assert.Equal(Visibility.Collapsed, close.Visibility);
        window.Close();
    });

    [Fact]
    public Task The_docked_details_pane_keeps_its_close_button() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);
        ((System.Windows.Controls.ListBox)page.FindName("RowsList")).SelectedIndex = 2;
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        await LayOutAsync(page);

        var close = (UIElement)FindAll<HistoryDetailsPane>(page).Single().FindName("CloseButton");

        Assert.True(host.Details.CanClose);
        Assert.Equal(Visibility.Visible, close.Visibility);
    });
}
