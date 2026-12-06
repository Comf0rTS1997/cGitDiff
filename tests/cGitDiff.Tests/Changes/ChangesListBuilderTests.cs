using cGitDiff.Changes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesListBuilderTests
{
    private static readonly IReadOnlyDictionary<string, LfsMark> NoMarks = new Dictionary<string, LfsMark>();

    [Fact]
    public void Lists_staged_then_unstaged_each_under_its_header()
    {
        ChangesListContent content = Build([ChangesEntries.Unstaged("u.txt"), ChangesEntries.Staged("s.txt")]);

        Assert.Equal(["Staged (1)", "s.txt", "Unstaged (1)", "u.txt"], Describe(content));
        Assert.Equal(0, content.ConflictCount);
        Assert.Equal(1, content.StagedCount);
        Assert.Equal(1, content.UnstagedCount);
    }

    [Fact]
    public void Puts_conflicts_first_and_only_when_there_are_some()
    {
        ChangesListContent content = Build([ChangesEntries.Conflicted("c.txt"), ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt")]);

        Assert.Equal(["Conflicts (1)", "c.txt", "Staged (1)", "s.txt", "Unstaged (1)", "u.txt"], Describe(content));
    }

    [Fact]
    public void Shows_a_file_with_staged_and_unstaged_edits_in_both_groups()
    {
        ChangesListContent content = Build([ChangesEntries.Both("a.txt")]);

        Assert.Equal(["Staged (1)", "a.txt", "Unstaged (1)", "a.txt"], Describe(content));
    }

    [Fact]
    public void Shows_a_hint_under_an_empty_group()
    {
        ChangesListContent content = Build([ChangesEntries.Unstaged("u.txt")]);

        Assert.Equal(["Staged (0)", "Stage files, hunks or lines to commit them", "Unstaged (1)", "u.txt"], Describe(content));
    }

    [Fact]
    public void Shows_a_clean_tree_as_two_empty_groups()
    {
        ChangesListContent content = Build([]);

        Assert.Equal(["Staged (0)", "Stage files, hunks or lines to commit them", "Unstaged (0)", "Nothing to stage"], Describe(content));
    }

    [Fact]
    public void Sorts_paths_without_regard_to_case()
    {
        ChangesListContent content = Build([ChangesEntries.Unstaged("b.txt"), ChangesEntries.Unstaged("A.txt"), ChangesEntries.Unstaged("c.txt")]);

        Assert.Equal(["A.txt", "b.txt", "c.txt"], Files(content).Select(file => file.Path).ToArray());
    }

    [Fact]
    public void Keeps_the_files_of_a_folder_together_whatever_their_neighbours_are_called()
    {
        ChangesListContent content = Build([
            ChangesEntries.Unstaged("a/z.txt"),
            ChangesEntries.Unstaged("a.txt"),
            ChangesEntries.Unstaged("a-b.txt"),
            ChangesEntries.Unstaged("a/b.txt"),
            ChangesEntries.Unstaged("a0.txt")]);

        string[] paths = Files(content).Select(file => file.Path).ToArray();
        int first = Array.IndexOf(paths, "a/b.txt");

        Assert.Equal("a/z.txt", paths[first + 1]);
    }

    [Fact]
    public void Shows_a_staged_rename_as_old_to_new()
    {
        ChangesListContent content = Build([ChangesEntries.Renamed("new.txt", "old.txt")]);

        ChangesFileItem rename = Assert.Single(Files(content));
        Assert.True(rename.IsRename);
        Assert.Equal("old.txt → new.txt", rename.RenameText);
    }

    [Fact]
    public void Filters_by_path_and_original_path_ignoring_case()
    {
        ChangesListContent content = Build(
            [ChangesEntries.Unstaged("src/Alpha.cs"), ChangesEntries.Unstaged("docs/readme.md"), ChangesEntries.Renamed("x.txt", "src/old.cs")],
            new ChangesListOptions("SRC", false, new HashSet<string>()));

        Assert.Equal(["src/Alpha.cs", "x.txt"], Files(content).Select(file => file.Path).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void Tells_when_the_filter_hides_every_file_of_a_group()
    {
        ChangesListContent content = Build([ChangesEntries.Unstaged("a.txt")], new ChangesListOptions("zzz", false, new HashSet<string>()));

        Assert.Contains("No files match the filter", Describe(content));
        Assert.Equal(1, content.UnstagedCount);
    }

    [Fact]
    public void Attaches_the_lfs_mark_of_a_path()
    {
        var marks = new Dictionary<string, LfsMark> { ["big.bin"] = new LfsMark(true, "me", true) };

        ChangesListContent content = ChangesListBuilder.Build([ChangesEntries.Unstaged("big.bin"), ChangesEntries.Unstaged("a.txt")], marks, Options());

        ChangesFileItem big = Files(content).Single(file => file.Path == "big.bin");
        Assert.True(big.IsLfs);
        Assert.True(big.IsLockedByMe);
        Assert.Null(Files(content).Single(file => file.Path == "a.txt").Lfs);
    }

    [Fact]
    public void Lays_out_a_tree_with_one_row_per_directory_holding_its_full_path()
    {
        ChangesListContent content = Build(
            [ChangesEntries.Unstaged("src/core/a.cs"), ChangesEntries.Unstaged("src/core/b.cs"), ChangesEntries.Unstaged("src/app/c.cs"), ChangesEntries.Unstaged("top.txt")],
            new ChangesListOptions(string.Empty, true, new HashSet<string>()));

        Assert.Equal(
            ["Staged (0)", "Stage files, hunks or lines to commit them", "Unstaged (4)", "(root)", "top.txt", "src/app", "c.cs", "src/core", "a.cs", "b.cs"],
            Describe(content));
        Assert.Equal(["top.txt", "c.cs", "a.cs", "b.cs"], Files(content).Select(file => file.FileName).ToArray());
        Assert.All(Files(content), file => Assert.Equal(1, file.Depth));
        Assert.Equal(["(root)", "src/app", "src/core"], content.Items.OfType<ChangesFolderItem>().Select(folder => folder.Name).ToArray());
    }

    [Fact]
    public void A_directory_that_is_only_a_parent_gets_no_row_of_its_own()
    {
        ChangesListContent content = Build(
            [ChangesEntries.Unstaged("a/b/c/deep.cs")],
            new ChangesListOptions(string.Empty, true, new HashSet<string>()));

        Assert.Equal("a/b/c", Assert.Single(content.Items.OfType<ChangesFolderItem>()).Name);
    }

    [Fact]
    public void Files_of_one_directory_stay_under_its_row_even_when_a_subdirectory_sorts_between_them()
    {
        ChangesListContent content = Build(
            [ChangesEntries.Unstaged("a/b.txt"), ChangesEntries.Unstaged("a/c/d.txt"), ChangesEntries.Unstaged("a/e.txt")],
            new ChangesListOptions(string.Empty, true, new HashSet<string>()));

        Assert.Equal(
            ["Staged (0)", "Stage files, hunks or lines to commit them", "Unstaged (3)", "a", "b.txt", "e.txt", "a/c", "d.txt"],
            Describe(content));
    }

    [Fact]
    public void Only_the_topmost_group_header_is_marked_first_so_it_gets_no_rule()
    {
        ChangesGroupHeaderItem[] withConflicts = [.. Build([ChangesEntries.Conflicted("c.txt"), ChangesEntries.Staged("s.txt")]).Items.OfType<ChangesGroupHeaderItem>()];
        ChangesGroupHeaderItem[] withoutConflicts = [.. Build([ChangesEntries.Staged("s.txt")]).Items.OfType<ChangesGroupHeaderItem>()];

        Assert.Equal([true, false, false], withConflicts.Select(header => header.IsFirst).ToArray());
        Assert.Equal([ChangesGroupKind.Conflicts, ChangesGroupKind.Staged, ChangesGroupKind.Unstaged], withConflicts.Select(header => header.Kind).ToArray());
        Assert.Equal([true, false], withoutConflicts.Select(header => header.IsFirst).ToArray());
    }

    [Fact]
    public void Each_group_menu_button_names_its_own_group()
    {
        ChangesGroupHeaderItem[] headers = [.. Build([ChangesEntries.Staged("s.txt"), ChangesEntries.Unstaged("u.txt")]).Items.OfType<ChangesGroupHeaderItem>()];

        Assert.Equal("More staged actions", headers.Single(header => header.Kind == ChangesGroupKind.Staged).MenuToolTip);
        Assert.Equal("More unstaged actions", headers.Single(header => header.Kind == ChangesGroupKind.Unstaged).MenuToolTip);
    }

    [Fact]
    public void An_untracked_folder_entry_shows_its_name_with_a_slash_and_not_an_empty_name()
    {
        ChangesFileItem folder = Assert.Single(Files(Build([ChangesEntries.Untracked("tools/gen/")])));

        Assert.Equal("gen/", folder.FileName);
        Assert.Equal("tools", folder.Directory);
    }

    [Fact]
    public void Hides_the_rows_below_a_collapsed_folder_but_keeps_its_own_row()
    {
        var collapsed = new HashSet<string> { ChangesFolderItem.KeyOf(ChangesGroupKind.Unstaged, "src") };

        ChangesListContent content = Build(
            [ChangesEntries.Unstaged("src/core/a.cs"), ChangesEntries.Unstaged("src/b.cs"), ChangesEntries.Unstaged("top.txt")],
            new ChangesListOptions(string.Empty, true, collapsed));

        Assert.Equal(["Staged (0)", "Stage files, hunks or lines to commit them", "Unstaged (3)", "(root)", "top.txt", "src", "src/core", "a.cs"], Describe(content));
        Assert.False(content.Items.OfType<ChangesFolderItem>().Single(folder => folder.Path == "src").IsExpanded);
    }

    [Fact]
    public void Collapses_one_group_without_touching_the_same_folder_in_another()
    {
        var collapsed = new HashSet<string> { ChangesFolderItem.KeyOf(ChangesGroupKind.Staged, "src") };

        ChangesListContent content = Build(
            [ChangesEntries.Both("src/a.cs")],
            new ChangesListOptions(string.Empty, true, collapsed));

        Assert.Equal(["Staged (1)", "src", "Unstaged (1)", "src", "a.cs"], Describe(content));
    }

    [Fact]
    public void Builds_twenty_thousand_entries_into_one_flat_list()
    {
        StatusEntry[] entries = [.. Enumerable.Range(0, 20_000).Select(i => ChangesEntries.Unstaged($"dir{i % 200}/file{i}.cs"))];

        ChangesListContent content = ChangesListBuilder.Build(entries, NoMarks, Options());

        Assert.Equal(20_000, Files(content).Count);
        Assert.Equal(20_000 + 3, content.Items.Count);
    }

    private static ChangesListOptions Options()
    {
        return new ChangesListOptions(string.Empty, false, new HashSet<string>());
    }

    private static ChangesListContent Build(StatusEntry[] entries)
    {
        return ChangesListBuilder.Build(entries, NoMarks, Options());
    }

    private static ChangesListContent Build(StatusEntry[] entries, ChangesListOptions options)
    {
        return ChangesListBuilder.Build(entries, NoMarks, options);
    }

    private static List<ChangesFileItem> Files(ChangesListContent content)
    {
        return [.. content.Items.OfType<ChangesFileItem>()];
    }

    private static string[] Describe(ChangesListContent content)
    {
        return [.. content.Items.Select(item => item switch
        {
            ChangesGroupHeaderItem header => header.Caption,
            ChangesFileItem file => file.IsRename ? file.RenameText : file.Depth > 0 ? file.FileName : file.Path,
            ChangesFolderItem folder => folder.Name,
            ChangesPlaceholderItem placeholder => placeholder.Text,
            _ => throw new InvalidOperationException("Unknown row."),
        })];
    }
}
