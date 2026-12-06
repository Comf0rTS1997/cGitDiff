using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Reflog;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.History;

/// <summary>The success toasts of a reset and a rebase carry an Undo button that goes through the same undo as the Reflog window.</summary>
public sealed class HistoryUndoToastTests
{
    private const string UndoLabel = "Undo";
    private const int SoftReset = 0;
    private const int TargetRow = 3;

    private static async Task<HistoryTestHost> ActivatedAsync()
    {
        var host = new HistoryTestHost(HistoryTestGraph.Linear(30));
        GitObjectId head = HistoryTestGraph.IdOf("c0");
        LocalBranchInfo[] branches = [new("main", head, true, null, 0, 0, false, null, DateTimeOffset.UnixEpoch)];
        host.Refs.Refs = new RepoRefs(branches, [], [], new RepoHeadInfo("main", head), null);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        return host;
    }

    private static MenuItemModel ItemNamed(IEnumerable<MenuItemModel> items, string header) => items.Single(item => item.Header == header);

    private static Task Invoke(MenuItemModel item) => ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

    private static IReadOnlyList<MenuItemModel> MenuOfRow(HistoryTestHost host) => host.Model.BuildCommitMenu((HistoryRowViewModel)host.Model.Rows[TargetRow]!);

    [Fact]
    public async Task A_reset_says_so_with_an_undo_button_that_runs_the_undo_after_asking()
    {
        using HistoryTestHost host = await ActivatedAsync();
        await Invoke(ItemNamed(MenuOfRow(host), "Reset main to here").Children[SoftReset]);

        (ToastKind kind, string text, ToastAction action) = Assert.Single(host.Toasts.ActionToasts);
        Assert.Equal(ToastKind.Success, kind);
        Assert.StartsWith("main reset to ", text, StringComparison.Ordinal);
        Assert.Equal(UndoLabel, action.Label);
        Assert.Equal(0, host.UndoService.Undone);

        action.Invoke();
        await HistoryTestHost.WaitUntilAsync(() => host.UndoService.Undone == 1);

        Assert.Contains(host.Dialogs.Confirms, request => request.Title == "Undo last operation?");
    }

    [Fact]
    public async Task The_undo_button_of_a_reset_says_so_when_there_is_nothing_left_to_undo()
    {
        using HistoryTestHost host = await ActivatedAsync();
        await Invoke(ItemNamed(MenuOfRow(host), "Reset main to here").Children[SoftReset]);
        host.UndoService.Plan = null;

        host.Toasts.ActionToasts.Single().Action.Invoke();
        await HistoryTestHost.WaitUntilAsync(() => host.Toasts.Toasts.Any(toast => toast.Text == ReflogUndoActions.NothingToUndoMessage));

        Assert.Equal(0, host.UndoService.Undone);
        Assert.DoesNotContain(host.Dialogs.Confirms, request => request.Title == "Undo last operation?");
    }

    [Fact]
    public async Task A_rebase_says_so_with_an_undo_button()
    {
        using HistoryTestHost host = await ActivatedAsync();

        await Invoke(ItemNamed(MenuOfRow(host), "Rebase main onto here"));

        (_, string text, ToastAction action) = Assert.Single(host.Toasts.ActionToasts);
        Assert.StartsWith("Rebased main onto ", text, StringComparison.Ordinal);
        Assert.Equal(UndoLabel, action.Label);
    }

    [Fact]
    public async Task A_cherry_pick_and_a_revert_stay_plain_toasts()
    {
        using HistoryTestHost host = await ActivatedAsync();

        await Invoke(ItemNamed(MenuOfRow(host), "Cherry-pick onto main"));
        await Invoke(ItemNamed(MenuOfRow(host), "Revert commit"));

        Assert.Empty(host.Toasts.ActionToasts);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.StartsWith("Cherry-picked ", StringComparison.Ordinal));
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.StartsWith("Reverted ", StringComparison.Ordinal));
    }
}
