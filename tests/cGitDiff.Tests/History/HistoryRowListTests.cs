using System.Collections.Specialized;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;
using cGitDiff.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryRowListTests
{
    private const int MaxAliveRows = 1024;
    private const int RefreshEventsPerRow = 6;

    private static (HistoryRowList List, HistoryRowContext Context) Build(int commits)
    {
        HistoryCommitStore store = new HistoryTestGraph().Fill(HistoryTestGraph.Linear(commits)).ToStore();
        var layout = new HistoryGraphLayout(HistoryGraphLayoutOptions.Default);
        layout.Extend(store);
        var context = new HistoryRowContext(store, layout, HistoryRefIndex.Empty, TimeProvider.System, new BisectInactiveSession());
        var list = new HistoryRowList();
        list.Reset(context);
        return (list, context);
    }

    [Fact]
    public void Row_view_models_are_made_only_when_a_row_is_asked_for()
    {
        (HistoryRowList list, _) = Build(5000);

        Assert.Equal(5000, list.Count);
        Assert.Equal(0, list.MadeRowCount);

        _ = list[10];
        _ = list[11];
        _ = list[10];

        Assert.Equal(2, list.MadeRowCount);
        Assert.Same(list[10], list[10]);
    }

    [Fact]
    public void Appending_while_a_view_listens_keeps_only_a_bounded_number_of_row_view_models()
    {
        HistoryCommitStore store = new();
        var layout = new HistoryGraphLayout(HistoryGraphLayoutOptions.Default);
        var context = new HistoryRowContext(store, layout, HistoryRefIndex.Empty, TimeProvider.System, new BisectInactiveSession());
        var list = new HistoryRowList();
        list.Reset(context);
        int announced = 0;
        list.CollectionChanged += (_, _) => announced++;

        store.Append(HistoryTestGraph.Linear(2000).ToArray());
        layout.Extend(store);
        list.NotifyAppended(0, 2000);

        Assert.Equal(2000, announced);
        Assert.InRange(list.MadeRowCount, 1, MaxAliveRows);
        Assert.Equal(2000, list.Count);
    }

    [Fact]
    public void A_refresh_reaches_only_the_rows_handed_out_most_recently()
    {
        const int scrolled = 10_000;
        (HistoryRowList list, _) = Build(scrolled);
        int refreshed = 0;
        var rows = new List<HistoryRowViewModel>();

        for (int index = 0; index < scrolled; index++)
        {
            var row = (HistoryRowViewModel)list[index]!;
            row.PropertyChanged += (_, _) => refreshed++;
            rows.Add(row);
        }

        list.RefreshRows();
        int afterRefresh = refreshed;
        rows[0].Refresh();

        Assert.InRange(afterRefresh, 1, MaxAliveRows * RefreshEventsPerRow);
        Assert.True(afterRefresh < scrolled, "Every row was refreshed.");
        Assert.True(refreshed > afterRefresh, "A row far from the end should not have been refreshed by the list.");
    }

    [Fact]
    public void The_row_a_view_still_shows_is_found_by_its_index_even_after_many_others_were_made()
    {
        (HistoryRowList list, _) = Build(3000);
        object shown = list[40]!;

        for (int index = 100; index < 3000; index++)
        {
            _ = list[index];
        }

        Assert.Equal(40, list.IndexOf(shown));
        Assert.Equal(-1, list.IndexOf(HistoryRowViewModel.CreateUncommitted(1)));
    }

    [Fact]
    public void Index_of_a_row_is_answered_without_walking_the_list()
    {
        (HistoryRowList list, _) = Build(5000);
        object row = list[4321]!;

        Assert.Equal(4321, list.IndexOf(row));
        Assert.True(list.Contains(row));
        Assert.Equal(-1, list.IndexOf(new object()));
        Assert.Equal(1, list.MadeRowCount);
    }

    [Fact]
    public void An_appended_page_raises_one_add_per_row_and_the_count_grows_with_each()
    {
        HistoryCommitStore store = new();
        var layout = new HistoryGraphLayout(HistoryGraphLayoutOptions.Default);
        var context = new HistoryRowContext(store, layout, HistoryRefIndex.Empty, TimeProvider.System, new BisectInactiveSession());
        var list = new HistoryRowList();
        list.Reset(context);
        List<(int Index, int CountAtTheTime)> events = [];
        list.CollectionChanged += (_, args) =>
        {
            Assert.Equal(NotifyCollectionChangedAction.Add, args.Action);
            events.Add((args.NewStartingIndex, list.Count));
        };

        store.Append(HistoryTestGraph.Linear(4).ToArray());
        layout.Extend(store);
        list.NotifyAppended(0, 4);

        Assert.Equal([(0, 1), (1, 2), (2, 3), (3, 4)], events);
    }

    [Fact]
    public void The_uncommitted_row_sits_in_front_and_shifts_the_commit_rows()
    {
        (HistoryRowList list, _) = Build(10);
        List<NotifyCollectionChangedAction> actions = [];
        list.CollectionChanged += (_, args) => actions.Add(args.Action);

        list.SetUncommitted(4);
        list.SetUncommitted(6);
        HistoryRowViewModel top = (HistoryRowViewModel)list[0]!;
        Assert.True(top.IsUncommitted);
        Assert.Equal(6, top.UncommittedCount);
        Assert.Equal(11, list.Count);
        Assert.Equal(0, ((HistoryRowViewModel)list[1]!).CommitIndex);
        Assert.Equal(1, list.RowOfCommit(0));
        Assert.Equal(0, list.CommitOfRow(1));

        list.SetUncommitted(0);

        Assert.Equal(10, list.Count);
        Assert.Equal([NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Replace, NotifyCollectionChangedAction.Remove], actions);
    }

    [Fact]
    public void Selection_flags_follow_rows_that_exist_and_rows_made_later()
    {
        (HistoryRowList list, _) = Build(20);
        HistoryRowViewModel early = (HistoryRowViewModel)list[3]!;

        list.SetSelection(3, 8);
        HistoryRowViewModel late = (HistoryRowViewModel)list[8]!;

        Assert.True(early.IsSelected);
        Assert.True(late.IsCompared);

        list.SetSelection(5, HistoryRowViewModel.NoCommit);

        Assert.False(early.IsSelected);
        Assert.False(late.IsCompared);
        Assert.True(((HistoryRowViewModel)list[5]!).IsSelected);
    }

    [Fact]
    public void A_reset_drops_every_row_and_the_list_cannot_be_edited()
    {
        (HistoryRowList list, _) = Build(30);
        _ = list[2];
        int resets = 0;
        list.CollectionChanged += (_, args) => resets += args.Action == NotifyCollectionChangedAction.Reset ? 1 : 0;

        list.Reset(null);

        Assert.Equal(1, resets);
        Assert.Empty(list);
        Assert.Throws<NotSupportedException>(() => list.Add(new object()));
        Assert.Throws<NotSupportedException>(() => list.RemoveAt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => list[0]);
    }

    [Fact]
    public void A_row_reads_its_text_from_the_store()
    {
        (HistoryRowList list, _) = Build(10);

        var row = (HistoryRowViewModel)list[3]!;

        Assert.Equal("c3", row.Subject);
        Assert.Equal("Test User", row.AuthorName);
        Assert.Equal(7, row.ShortSha.Length);
        Assert.False(row.IsMerge);
        Assert.Empty(row.VisiblePills);
        Assert.Null(row.OverflowText);
        Assert.Equal(HistoryBisectRowState.Off, row.BisectState);
    }
}
