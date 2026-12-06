using System.Windows.Input;
using cGitDiff.Core.Rebase;
using cGitDiff.Rebase;
using cGitDiff.Tests.Pickers;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseTodoDialogViewModelTests
{
    private const string Todo = "pick 1111111 # first\npick 2222222 # second\nexec make test\npick 3333333 # third\n";

    private readonly RebaseTodoService todos = new();
    private readonly List<string> loaded = [];

    [Fact]
    public void Every_line_of_the_todo_becomes_a_row_and_the_footer_counts_the_commits()
    {
        RebaseTodoDialogViewModel model = Create(Todo);

        Assert.Equal(4, model.Rows.Count);
        Assert.False(model.Rows[2].IsCommit);
        Assert.Equal("exec make test", model.Rows[2].Subject);
        Assert.Equal("3 commits after rebase · drag rows or use Alt+↑/↓ · keys P R E S F D set the action of the focused row", model.FooterText);
        Assert.True(model.CanConfirm);
    }

    [Fact]
    public void Squash_and_fixup_are_offered_only_from_the_second_kept_row_on()
    {
        RebaseTodoDialogViewModel model = Create(Todo);

        Assert.DoesNotContain(RebaseTodoAction.Squash, model.Rows[0].AvailableActions);
        Assert.DoesNotContain(RebaseTodoAction.Fixup, model.Rows[0].AvailableActions);
        Assert.Contains(RebaseTodoAction.Squash, model.Rows[1].AvailableActions);

        model.Rows[0].Action = RebaseTodoAction.Drop;

        Assert.DoesNotContain(RebaseTodoAction.Squash, model.Rows[1].AvailableActions);
    }

    [Fact]
    public void A_squash_that_loses_its_commit_to_join_turns_back_into_a_pick()
    {
        RebaseTodoDialogViewModel model = Create(Todo);
        model.Rows[1].Action = RebaseTodoAction.Squash;

        model.MoveRow(1, 0);

        Assert.Equal(RebaseTodoAction.Pick, model.Rows[0].Action);
        Assert.True(model.CanConfirm);
    }

    [Fact]
    public void Dropping_every_commit_leaves_nothing_to_start()
    {
        RebaseTodoDialogViewModel model = Create(Todo);

        foreach (var row in model.Rows.Where(row => row.IsCommit))
        {
            row.Action = RebaseTodoAction.Drop;
        }

        Assert.False(model.CanConfirm);
        Assert.Equal(0, model.ResultingCommitCount);
        Assert.True(model.Rows[0].IsDropped);
    }

    [Fact]
    public void Squash_and_fixup_fold_into_the_commit_before_them_in_the_count()
    {
        RebaseTodoDialogViewModel model = Create(Todo);

        model.Rows[1].Action = RebaseTodoAction.Squash;
        model.Rows[3].Action = RebaseTodoAction.Fixup;

        Assert.Equal(1, model.ResultingCommitCount);
    }

    [Fact]
    public void Moving_rows_reorders_the_lines_handed_back_to_git()
    {
        RebaseTodoDialogViewModel model = Create(Todo);

        model.MoveRow(0, 3);

        Assert.Equal(["2222222", "exec make test", "3333333", "1111111"], model.ToLines().Select(Describe));
        Assert.Same(model.Rows[3], model.SelectedRow);
    }

    [Fact]
    public void The_move_commands_shift_the_selected_row_and_stop_at_the_ends()
    {
        RebaseTodoDialogViewModel model = Create(Todo);
        model.SelectedRow = model.Rows[1];

        model.MoveUpCommand.Execute(null);
        model.MoveUpCommand.Execute(null);

        Assert.Equal("2222222", model.Rows[0].CommitId);
        model.SelectedRow = model.Rows[3];
        model.MoveDownCommand.Execute(null);
        Assert.Equal("3333333", model.Rows[3].CommitId);
    }

    [Theory]
    [InlineData(Key.P, RebaseTodoAction.Pick)]
    [InlineData(Key.S, RebaseTodoAction.Squash)]
    [InlineData(Key.F, RebaseTodoAction.Fixup)]
    [InlineData(Key.R, RebaseTodoAction.Reword)]
    [InlineData(Key.E, RebaseTodoAction.Edit)]
    [InlineData(Key.D, RebaseTodoAction.Drop)]
    public void The_action_keys_set_the_action_of_the_selected_row(Key key, RebaseTodoAction expected)
    {
        RebaseTodoDialogViewModel model = Create(Todo);
        model.SelectedRow = model.Rows[1];

        Assert.True(model.TryApplyKey(key));

        Assert.Equal(expected, model.Rows[1].Action);
    }

    [Fact]
    public void The_squash_key_is_refused_on_the_first_row_and_other_keys_are_no_actions()
    {
        RebaseTodoDialogViewModel model = Create(Todo);
        model.SelectedRow = model.Rows[0];

        Assert.False(model.TryApplyKey(Key.S));
        Assert.False(model.TryApplyKey(Key.F));
        Assert.False(model.TryApplyKey(Key.X));
        Assert.Equal(RebaseTodoAction.Pick, model.Rows[0].Action);
    }

    [Fact]
    public async Task Choosing_reword_loads_the_message_once_and_hands_it_back_with_the_row()
    {
        RebaseTodoDialogViewModel model = Create(Todo);

        model.Rows[1].Action = RebaseTodoAction.Reword;
        await PickerWait.UntilAsync(() => model.Rows[1].Message is not null);
        model.Rows[1].Action = RebaseTodoAction.Pick;
        model.Rows[1].Action = RebaseTodoAction.Reword;

        Assert.Equal("message of 2222222", model.Rows[1].Message);
        Assert.Single(loaded);
        Assert.True(model.Rows[1].ShowMessage);
        var line = Assert.IsType<RebaseTodoCommit>(model.ToLines()[1]);
        Assert.Equal(RebaseTodoAction.Reword, line.Action);
        Assert.Equal("message of 2222222", line.NewMessage);
    }

    [Fact]
    public async Task A_blank_reword_message_stops_the_start_and_says_why()
    {
        RebaseTodoDialogViewModel model = Create(Todo);
        model.Rows[1].Action = RebaseTodoAction.Reword;
        await PickerWait.UntilAsync(() => model.Rows[1].Message is not null);

        model.Rows[1].Message = "  ";

        Assert.False(model.CanConfirm);
        Assert.Equal(RebaseTodoService.EmptyMessageMessage, model.Problem);
    }

    [Fact]
    public void A_row_that_is_not_reworded_hands_back_no_message()
    {
        RebaseTodoDialogViewModel model = Create(Todo);

        Assert.Null(Assert.IsType<RebaseTodoCommit>(model.ToLines()[0]).NewMessage);
    }

    private static string Describe(RebaseTodoLine line)
    {
        return line is RebaseTodoCommit commit ? commit.CommitId : ((RebaseTodoPassthrough)line).Text;
    }

    private RebaseTodoDialogViewModel Create(string todo)
    {
        return new RebaseTodoDialogViewModel(
            todos.Parse(todo),
            todos,
            id =>
            {
                loaded.Add(id);
                return Task.FromResult($"message of {id}");
            });
    }

    [Fact]
    public void A_fixup_option_does_not_follow_the_row_when_its_action_changes_or_it_moves_to_the_top()
    {
        RebaseTodoDialogViewModel model = Create("pick 1111111 # first\nfixup -C 2222222 # amend! first\n");
        Assert.Equal("pick 1111111 # first\nfixup -C 2222222 # amend! first\n", todos.Serialize(model.ToLines()));

        model.Rows[1].Action = RebaseTodoAction.Pick;
        Assert.Equal("pick 1111111 # first\npick 2222222 # amend! first\n", todos.Serialize(model.ToLines()));

        RebaseTodoDialogViewModel moved = Create("pick 1111111 # first\nfixup -C 2222222 # amend! first\n");
        moved.MoveRow(1, 0);
        Assert.Equal("pick 2222222 # amend! first\npick 1111111 # first\n", todos.Serialize(moved.ToLines()));
    }

    [Fact]
    public void A_subject_that_starts_with_a_hash_sign_keeps_it_in_the_row()
    {
        RebaseTodoDialogViewModel model = Create("pick 1111111 # #123 fix the thing\n");

        Assert.Equal("#123 fix the thing", model.Rows[0].Subject);
    }

    [Fact]
    public async Task The_inline_box_edits_the_first_line_of_the_reworded_message_and_keeps_the_body()
    {
        RebaseTodoDialogViewModel model = Create(Todo);
        model.Rows[1].Action = RebaseTodoAction.Reword;
        await PickerWait.UntilAsync(() => model.Rows[1].Message is not null);
        model.Rows[1].Message = "old subject\n\nbody line one\nbody line two";

        Assert.Equal("old subject", model.Rows[1].MessageSubject);
        model.Rows[1].MessageSubject = "new subject";

        Assert.Equal("new subject\n\nbody line one\nbody line two", model.Rows[1].Message);
        Assert.Equal("new subject\n\nbody line one\nbody line two", Assert.IsType<RebaseTodoCommit>(model.ToLines()[1]).NewMessage);
    }

    [Fact]
    public async Task A_subject_typed_with_a_line_break_stays_one_line()
    {
        RebaseTodoDialogViewModel model = Create(Todo);
        model.Rows[1].Action = RebaseTodoAction.Reword;
        await PickerWait.UntilAsync(() => model.Rows[1].Message is not null);

        model.Rows[1].MessageSubject = "one\ntwo";

        Assert.Equal("one two", model.Rows[1].MessageSubject);
    }

    [Theory]
    [InlineData(RebaseTodoAction.Pick, "pick")]
    [InlineData(RebaseTodoAction.Fixup, "fixup")]
    [InlineData(RebaseTodoAction.Edit, "edit")]
    public void The_action_selector_shows_the_word_git_uses(RebaseTodoAction action, string expected)
    {
        Assert.Equal(expected, new RebaseActionNameConverter().Convert(action, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
    }
}
