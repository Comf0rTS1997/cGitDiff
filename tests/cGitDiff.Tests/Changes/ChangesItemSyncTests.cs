using System.Collections.Specialized;
using cGitDiff.Changes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesItemSyncTests
{
    private static readonly IReadOnlyDictionary<string, LfsMark> NoMarks = new Dictionary<string, LfsMark>();

    private readonly ChangesItemCollection target = [];
    private readonly List<NotifyCollectionChangedAction> actions = [];

    public ChangesItemSyncTests()
    {
        target.CollectionChanged += (_, e) => actions.Add(e.Action);
    }

    [Fact]
    public void The_first_fill_is_one_reset()
    {
        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));

        Assert.Equal([NotifyCollectionChangedAction.Reset], actions);
        Assert.Equal(["a.txt", "b.txt"], Files().Select(file => file.Path).ToArray());
    }

    [Fact]
    public void Identical_rows_change_nothing_and_keep_the_same_objects()
    {
        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));
        ChangesListItem[] before = [.. target];
        actions.Clear();

        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));

        Assert.Empty(actions);
        Assert.All(before.Zip(target), pair => Assert.Same(pair.First, pair.Second));
    }

    [Fact]
    public void One_new_file_is_a_single_insert_and_the_other_rows_stay_put()
    {
        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("c.txt")));
        ChangesListItem[] before = [.. target];
        actions.Clear();

        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt")));

        Assert.Contains(NotifyCollectionChangedAction.Add, actions);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
        Assert.Equal(["a.txt", "b.txt", "c.txt"], Files().Select(file => file.Path).ToArray());
        Assert.Same(before.OfType<ChangesFileItem>().Single(file => file.Path == "a.txt"), Files().Single(file => file.Path == "a.txt"));
        Assert.Same(before.OfType<ChangesFileItem>().Single(file => file.Path == "c.txt"), Files().Single(file => file.Path == "c.txt"));
    }

    [Fact]
    public void A_file_that_left_is_a_single_remove()
    {
        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));
        actions.Clear();

        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt")));

        Assert.Contains(NotifyCollectionChangedAction.Remove, actions);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
        Assert.Equal(["a.txt"], Files().Select(file => file.Path).ToArray());
    }

    [Fact]
    public void A_file_whose_status_changed_is_replaced_in_place_without_moving_the_rest()
    {
        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));
        ChangesFileItem untouched = Files().Single(file => file.Path == "b.txt");
        actions.Clear();
        StatusEntry deleted = ChangesEntries.Unstaged("a.txt") with { WorktreeStatus = StatusCode.Deleted };

        ChangesItemSync.Apply(target, Rows(deleted, ChangesEntries.Unstaged("b.txt")));

        Assert.Equal([NotifyCollectionChangedAction.Replace], actions);
        Assert.Equal(StatusCode.Deleted, Files().Single(file => file.Path == "a.txt").Entry.WorktreeStatus);
        Assert.Same(untouched, Files().Single(file => file.Path == "b.txt"));
    }

    [Fact]
    public void The_group_count_in_a_header_is_refreshed_by_replacing_only_the_header()
    {
        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt")));
        actions.Clear();

        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));

        Assert.Equal("Unstaged (2)", target.OfType<ChangesGroupHeaderItem>().Single(header => header.Kind == ChangesGroupKind.Unstaged).Caption);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
    }

    [Fact]
    public void A_big_change_is_one_reset_not_hundreds_of_single_changes()
    {
        ChangesItemSync.Apply(target, Rows([.. Enumerable.Range(0, 10).Select(i => ChangesEntries.Unstaged($"old{i}.txt"))]));
        actions.Clear();

        ChangesItemSync.Apply(target, Rows([.. Enumerable.Range(0, ChangesItemSync.MaxIncrementalEdits + 1).Select(i => ChangesEntries.Unstaged($"new{i}.txt"))]));

        Assert.Equal([NotifyCollectionChangedAction.Reset], actions);
        Assert.Equal(ChangesItemSync.MaxIncrementalEdits + 1, Files().Count());
    }

    [Fact]
    public void Staging_a_file_moves_it_between_groups_with_a_few_changes()
    {
        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));
        actions.Clear();

        ChangesItemSync.Apply(target, Rows(ChangesEntries.Unstaged("b.txt"), ChangesEntries.Staged("a.txt")));

        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
        Assert.Equal([ChangesGroupKind.Staged, ChangesGroupKind.Unstaged], Files().Select(file => file.Group).Order().ToArray());
        Assert.Equal("Staged", ((ChangesGroupHeaderItem)target[0]).Title);
        Assert.Equal("a.txt", ((ChangesFileItem)target[1]).Path);
    }

    private IEnumerable<ChangesFileItem> Files()
    {
        return target.OfType<ChangesFileItem>();
    }

    private static IReadOnlyList<ChangesListItem> Rows(params StatusEntry[] entries)
    {
        return ChangesListBuilder.Build(entries, NoMarks, new ChangesListOptions(string.Empty, false, new HashSet<string>())).Items;
    }
}
