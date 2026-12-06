using cGitDiff.Changes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Changes;

/// <summary>Which files a refresh moves between the staged and unstaged groups, from the rows before and after it alone.</summary>
public sealed class ChangesSlideMovesTests
{
    private static readonly IReadOnlyDictionary<string, LfsMark> NoMarks = new Dictionary<string, LfsMark>();

    private static IReadOnlyList<ChangesListItem> Rows(params StatusEntry[] entries)
    {
        return ChangesListBuilder.Build(entries, NoMarks, new ChangesListOptions(string.Empty, false, new HashSet<string>())).Items;
    }

    private static IReadOnlyList<ChangesListItem> TreeRows(params StatusEntry[] entries)
    {
        return ChangesListBuilder.Build(entries, NoMarks, new ChangesListOptions(string.Empty, true, new HashSet<string>())).Items;
    }

    private static string[] Names(IReadOnlyList<ChangesSlideMove> moves)
    {
        return [.. moves.Select(move => $"{move.From.Group}>{move.To.Group}:{move.Path}")];
    }

    [Fact]
    public void Staging_an_unstaged_file_moves_its_row_from_the_unstaged_group_to_the_staged_one()
    {
        IReadOnlyList<ChangesListItem> before = Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        IReadOnlyList<ChangesListItem> after = Rows(ChangesEntries.Staged("a.txt"), ChangesEntries.Unstaged("b.txt"));

        IReadOnlyList<ChangesSlideMove> moves = ChangesSlideMoves.Between(before, after);

        Assert.Equal(["Unstaged>Staged:a.txt"], Names(moves));
        Assert.Same(before.OfType<ChangesFileItem>().Single(file => file.Path == "a.txt"), moves[0].From);
        Assert.Same(after.OfType<ChangesFileItem>().Single(file => file.Path == "a.txt"), moves[0].To);
    }

    [Fact]
    public void Unstaging_a_staged_file_moves_its_row_the_other_way()
    {
        IReadOnlyList<ChangesListItem> before = Rows(ChangesEntries.Staged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        IReadOnlyList<ChangesListItem> after = Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));

        Assert.Equal(["Staged>Unstaged:a.txt"], Names(ChangesSlideMoves.Between(before, after)));
    }

    [Fact]
    public void An_untracked_file_that_is_staged_moves_as_well()
    {
        StatusEntry added = new("new.txt", null, StatusCode.Added, StatusCode.Unmodified, StatusConflictKind.None, false, false);

        Assert.Equal(["Unstaged>Staged:new.txt"], Names(ChangesSlideMoves.Between(Rows(ChangesEntries.Untracked("new.txt")), Rows(added))));
    }

    [Fact]
    public void Staging_some_hunks_of_a_file_leaves_it_in_its_group_so_it_does_not_move()
    {
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Unstaged("a.txt")), Rows(ChangesEntries.Both("a.txt"))));
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Staged("a.txt")), Rows(ChangesEntries.Both("a.txt"))));
    }

    [Fact]
    public void A_file_that_was_in_both_groups_does_not_move_when_it_leaves_one_of_them()
    {
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Both("a.txt")), Rows(ChangesEntries.Staged("a.txt"))));
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Both("a.txt")), Rows(ChangesEntries.Unstaged("a.txt"))));
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Both("a.txt")), Rows(ChangesEntries.Both("a.txt"))));
    }

    [Fact]
    public void A_file_that_appears_or_disappears_without_a_counterpart_does_not_move()
    {
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Unstaged("a.txt")), Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Staged("b.txt"))));
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Staged("b.txt")), Rows(ChangesEntries.Unstaged("a.txt"))));
        Assert.Empty(ChangesSlideMoves.Between(Rows(), Rows(ChangesEntries.Staged("a.txt"))));
    }

    [Fact]
    public void A_conflict_that_is_resolved_into_the_staged_group_does_not_slide()
    {
        Assert.Empty(ChangesSlideMoves.Between(Rows(ChangesEntries.Conflicted("c.txt")), Rows(ChangesEntries.Staged("c.txt"))));
    }

    [Fact]
    public void Several_moves_come_in_the_order_of_the_new_rows_and_both_ways_at_once()
    {
        IReadOnlyList<ChangesListItem> before = Rows(ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("c.txt"), ChangesEntries.Unstaged("a.txt"), ChangesEntries.Both("p.txt"));
        IReadOnlyList<ChangesListItem> after = Rows(ChangesEntries.Unstaged("s.txt"), ChangesEntries.Staged("c.txt"), ChangesEntries.Staged("a.txt"), ChangesEntries.Staged("p.txt"));

        Assert.Equal(["Unstaged>Staged:a.txt", "Unstaged>Staged:c.txt", "Staged>Unstaged:s.txt"], Names(ChangesSlideMoves.Between(before, after)));
    }

    [Fact]
    public void Rows_under_folders_of_the_tree_layout_move_as_the_rows_of_the_list_do()
    {
        IReadOnlyList<ChangesListItem> before = TreeRows(ChangesEntries.Unstaged("src/a.cs"), ChangesEntries.Unstaged("src/b.cs"));
        IReadOnlyList<ChangesListItem> after = TreeRows(ChangesEntries.Staged("src/a.cs"), ChangesEntries.Unstaged("src/b.cs"));

        Assert.Equal(["Unstaged>Staged:src/a.cs"], Names(ChangesSlideMoves.Between(before, after)));
    }

    [Fact]
    public void A_row_the_filter_hides_on_either_side_does_not_move()
    {
        var filtered = new ChangesListOptions("b", false, new HashSet<string>());
        IReadOnlyList<ChangesListItem> before = ChangesListBuilder.Build([ChangesEntries.Unstaged("a.txt")], NoMarks, filtered).Items;
        IReadOnlyList<ChangesListItem> after = ChangesListBuilder.Build([ChangesEntries.Staged("a.txt")], NoMarks, filtered).Items;

        Assert.Empty(ChangesSlideMoves.Between(before, after));
    }

    [Fact]
    public void A_stage_of_many_files_finds_every_move_in_one_pass()
    {
        const int Files = 2000;
        StatusEntry[] unstaged = [.. Enumerable.Range(0, Files).Select(index => ChangesEntries.Unstaged($"src/file{index:0000}.cs"))];
        StatusEntry[] staged = [.. Enumerable.Range(0, Files).Select(index => ChangesEntries.Staged($"src/file{index:0000}.cs"))];

        IReadOnlyList<ChangesSlideMove> moves = ChangesSlideMoves.Between(Rows(unstaged), Rows(staged));

        Assert.Equal(Files, moves.Count);
        Assert.All(moves, move => Assert.Equal(move.From.Path, move.To.Path));
    }
}
