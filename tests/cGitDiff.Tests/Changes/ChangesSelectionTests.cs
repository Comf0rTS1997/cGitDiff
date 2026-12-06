using cGitDiff.Changes;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesSelectionTests
{
    private readonly ChangesSelection selection = new();

    [Fact]
    public void Selects_the_first_staged_file_by_default()
    {
        Attach(ChangesEntries.Unstaged("u.txt"), ChangesEntries.Staged("s.txt"));

        Assert.Equal("s.txt", selection.Primary!.Path);
        Assert.True(selection.Primary.IsPrimary);
        Assert.True(selection.Primary.IsSelected);
        Assert.Equal(1, selection.Count);
    }

    [Fact]
    public void Falls_back_to_the_first_unstaged_file_and_then_to_a_conflict()
    {
        Attach(ChangesEntries.Unstaged("u.txt"));
        Assert.Equal("u.txt", selection.Primary!.Path);

        Attach(ChangesEntries.Conflicted("c.txt"));
        Assert.Equal("c.txt", selection.Primary!.Path);
    }

    [Fact]
    public void Has_no_primary_for_an_empty_list()
    {
        Attach();

        Assert.Null(selection.Primary);
        Assert.Equal(0, selection.Count);
    }

    [Fact]
    public void A_plain_click_selects_only_that_file()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));

        selection.Click(File("b.txt"));
        selection.Toggle(File("c.txt"));
        selection.Click(File("a.txt"));

        Assert.Equal(["a.txt"], Paths());
        Assert.Equal("a.txt", selection.Primary!.Path);
    }

    [Fact]
    public void Ctrl_click_adds_and_removes_files_and_the_last_added_is_primary()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        selection.Click(File("a.txt"));

        selection.Toggle(File("c.txt"));
        Assert.Equal(["a.txt", "c.txt"], Paths());
        Assert.Equal("c.txt", selection.Primary!.Path);

        selection.Toggle(File("c.txt"));
        Assert.Equal(["a.txt"], Paths());
        Assert.Equal("a.txt", selection.Primary!.Path);
    }

    [Fact]
    public void Ctrl_click_never_deselects_the_only_selected_file()
    {
        Attach(ChangesEntries.Unstaged("a.txt"));
        selection.Click(File("a.txt"));

        selection.Toggle(File("a.txt"));

        Assert.Equal(["a.txt"], Paths());
    }

    [Fact]
    public void Shift_click_selects_the_range_from_the_anchor_in_either_direction()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"), ChangesEntries.Unstaged("d.txt"));
        selection.Click(File("b.txt"));

        selection.ExtendTo(File("d.txt"));
        Assert.Equal(["b.txt", "c.txt", "d.txt"], Paths());
        Assert.Equal("d.txt", selection.Primary!.Path);

        selection.ExtendTo(File("a.txt"));
        Assert.Equal(["a.txt", "b.txt"], Paths());
    }

    [Fact]
    public void Ctrl_click_moves_the_anchor_for_the_next_shift_click()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"), ChangesEntries.Unstaged("d.txt"));
        selection.Click(File("a.txt"));
        selection.Toggle(File("c.txt"));

        selection.ExtendTo(File("d.txt"));

        Assert.Equal(["c.txt", "d.txt"], Paths());
    }

    [Fact]
    public void A_range_can_cross_from_the_staged_group_into_the_unstaged_group()
    {
        Attach(ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt"));
        selection.Click(File(ChangesGroupKind.Staged, "s.txt"));

        selection.ExtendTo(File(ChangesGroupKind.Unstaged, "u.txt"));

        Assert.Equal(2, selection.Count);
    }

    [Fact]
    public void Escape_keeps_only_the_file_whose_diff_is_shown()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        selection.Click(File("a.txt"));
        selection.ExtendTo(File("c.txt"));

        selection.CollapseToPrimary();

        Assert.Equal(["c.txt"], Paths());
        Assert.Equal("c.txt", selection.Primary!.Path);
    }

    [Fact]
    public void Arrow_moves_follow_the_group_order_and_stop_at_the_ends()
    {
        Attach(ChangesEntries.Conflicted("c.txt"), ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt"));
        selection.Click(File("c.txt"));

        selection.Move(1, false);
        Assert.Equal("s.txt", selection.Primary!.Path);

        selection.Move(1, false);
        selection.Move(1, false);
        Assert.Equal("u.txt", selection.Primary!.Path);

        selection.Move(-5, false);
        Assert.Equal("c.txt", selection.Primary!.Path);
    }

    [Fact]
    public void Shift_arrow_extends_the_selection()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        selection.Click(File("a.txt"));

        selection.Move(1, true);
        selection.Move(1, true);

        Assert.Equal(["a.txt", "b.txt", "c.txt"], Paths());
    }

    [Fact]
    public void A_refresh_keeps_the_selection_and_the_primary_when_the_files_are_still_there()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        selection.Click(File("a.txt"));
        selection.Toggle(File("c.txt"));

        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));

        Assert.Equal(["a.txt", "c.txt"], Paths());
        Assert.Equal("c.txt", selection.Primary!.Path);
        Assert.True(selection.Primary.IsPrimary);
        Assert.True(File("a.txt").IsSelected);
        Assert.False(File("b.txt").IsSelected);
    }

    [Fact]
    public void A_file_that_moved_to_the_other_group_stays_selected_there()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        selection.Click(File("b.txt"));

        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Staged("b.txt"));

        Assert.Equal(ChangesGroupKind.Staged, selection.Primary!.Group);
        Assert.Equal("b.txt", selection.Primary.Path);
        Assert.Equal(1, selection.Count);
    }

    [Fact]
    public void A_file_that_vanished_hands_the_selection_to_the_next_file_of_its_group()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt"));
        selection.Click(File("b.txt"));

        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("c.txt"));

        Assert.Equal("c.txt", selection.Primary!.Path);
    }

    [Fact]
    public void The_last_file_vanishing_leaves_the_previous_one_selected()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));
        selection.Click(File("b.txt"));

        Attach(ChangesEntries.Unstaged("a.txt"));

        Assert.Equal("a.txt", selection.Primary!.Path);
    }

    [Fact]
    public void Selecting_a_path_picks_the_file_and_reports_a_missing_one()
    {
        Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"));

        Assert.True(selection.SelectPath("B.TXT"));
        Assert.Equal("b.txt", selection.Primary!.Path);
        Assert.False(selection.SelectPath("nothing.txt"));
    }

    [Fact]
    public void Raises_changed_for_user_changes_and_when_a_refresh_moves_the_primary_but_not_otherwise()
    {
        int raised = 0;
        selection.Changed += (_, _) => raised++;

        Assert.True(Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt")));
        Assert.Equal(1, raised);

        Assert.False(Attach(ChangesEntries.Unstaged("a.txt"), ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("c.txt")));
        Assert.Equal(1, raised);

        selection.Click(File("b.txt"));
        Assert.Equal(2, raised);

        Assert.True(Attach(ChangesEntries.Unstaged("a.txt")));
        Assert.Equal(3, raised);
        Assert.Equal("a.txt", selection.Primary!.Path);
    }

    [Fact]
    public void An_empty_attach_after_an_empty_attach_raises_nothing()
    {
        int raised = 0;
        selection.Changed += (_, _) => raised++;

        Assert.False(Attach());
        Assert.False(Attach());

        Assert.Equal(0, raised);
    }

    [Fact]
    public void Select_all_selects_every_file_and_keeps_the_primary()
    {
        Attach(ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt"));
        selection.Click(File(ChangesGroupKind.Unstaged, "u.txt"));

        selection.SelectAll();

        Assert.Equal(2, selection.Count);
        Assert.Equal("u.txt", selection.Primary!.Path);
    }

    private bool Attach(params StatusEntry[] entries)
    {
        ChangesListContent content = ChangesListBuilder.Build(
            entries,
            new Dictionary<string, cGitDiff.Core.Lfs.LfsMark>(),
            new ChangesListOptions(string.Empty, false, new HashSet<string>()));
        return selection.Attach(content.Items);
    }

    private string[] Paths()
    {
        return [.. selection.SelectedItems.Select(file => file.Path)];
    }

    private ChangesFileItem File(string path)
    {
        return selection.Files.First(file => file.Path == path);
    }

    private ChangesFileItem File(ChangesGroupKind group, string path)
    {
        return selection.Files.First(file => file.Group == group && file.Path == path);
    }
}
