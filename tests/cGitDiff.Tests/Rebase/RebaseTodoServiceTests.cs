using cGitDiff.Core.Rebase;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseTodoServiceTests
{
    private const string GitTodo = """
        pick 1111111 first change
        pick 2222222 second change
        exec make test
        pick 3333333 third change

        # Rebase 0000000..3333333 onto 0000000 (3 commands)
        #
        # Commands:
        # p, pick <commit> = use commit
        """;

    private readonly RebaseTodoService service = new();

    [Fact]
    public void Commit_lines_become_rows_and_other_commands_pass_through_untouched()
    {
        var lines = service.Parse(GitTodo);

        Assert.Equal(4, lines.Count);
        Assert.Equal(new RebaseTodoCommit(RebaseTodoAction.Pick, "1111111", "first change"), lines[0]);
        Assert.Equal(new RebaseTodoPassthrough("exec make test"), lines[2]);
        Assert.Equal("third change", Assert.IsType<RebaseTodoCommit>(lines[3]).Subject);
    }

    [Fact]
    public void Serializing_what_was_parsed_gives_back_the_command_lines_without_the_comments()
    {
        string text = service.Serialize(service.Parse(GitTodo));

        Assert.Equal("pick 1111111 # first change\npick 2222222 # second change\nexec make test\npick 3333333 # third change\n", text);
    }

    [Theory]
    [InlineData("p abc first", RebaseTodoAction.Pick)]
    [InlineData("r abc first", RebaseTodoAction.Reword)]
    [InlineData("e abc first", RebaseTodoAction.Edit)]
    [InlineData("s abc first", RebaseTodoAction.Squash)]
    [InlineData("f abc first", RebaseTodoAction.Fixup)]
    [InlineData("d abc first", RebaseTodoAction.Drop)]
    [InlineData("squash abc first", RebaseTodoAction.Squash)]
    public void Every_command_and_its_one_letter_form_is_understood(string line, RebaseTodoAction expected)
    {
        Assert.Equal(expected, Assert.IsType<RebaseTodoCommit>(Assert.Single(service.Parse(line))).Action);
    }

    [Fact]
    public void A_fixup_option_is_kept_apart_from_the_commit_id_and_written_back()
    {
        var commit = Assert.IsType<RebaseTodoCommit>(Assert.Single(service.Parse("fixup -C abc1234 amend! first")));

        Assert.Equal("-C", commit.Option);
        Assert.Equal("abc1234", commit.CommitId);
        Assert.Equal("fixup -C abc1234 # amend! first\n", service.Serialize([commit]));
    }

    [Fact]
    public void A_changed_action_is_written_with_the_full_command_word()
    {
        var edited = service.Parse("pick abc first\npick def second").Select(line => (RebaseTodoCommit)line).ToList();

        string text = service.Serialize([edited[1] with { Action = RebaseTodoAction.Reword }, edited[0] with { Action = RebaseTodoAction.Drop }]);

        Assert.Equal("reword def # second\ndrop abc # first\n", text);
    }

    [Fact]
    public void A_commit_without_a_subject_has_no_trailing_space()
    {
        Assert.Equal("pick abc\n", service.Serialize(service.Parse("pick abc")));
    }

    [Fact]
    public void The_comment_marker_newer_git_puts_before_the_subject_is_not_part_of_it()
    {
        var commit = Assert.IsType<RebaseTodoCommit>(Assert.Single(service.Parse("pick abc1234 # the subject")));

        Assert.Equal("the subject", commit.Subject);
    }

    [Fact]
    public void Windows_line_endings_in_the_todo_file_are_accepted()
    {
        Assert.Equal(2, service.Parse("pick a one\r\npick b two\r\n").Count);
    }

    [Fact]
    public void Squash_or_fixup_first_is_refused_even_after_dropped_commits()
    {
        var lines = service.Parse("drop abc one\nsquash def two\npick ghi three");

        Assert.Equal(RebaseTodoService.FirstCannotSquashMessage, service.Validate(lines));
        Assert.Null(service.Validate(service.Parse("pick abc one\nsquash def two")));
    }

    [Fact]
    public void A_reword_with_a_blank_message_is_refused_but_an_untouched_one_is_fine()
    {
        var reword = new RebaseTodoCommit(RebaseTodoAction.Reword, "abc", "one");

        Assert.Null(service.Validate([reword]));
        Assert.Null(service.Validate([reword with { NewMessage = "better" }]));
        Assert.Equal(RebaseTodoService.EmptyMessageMessage, service.Validate([reword with { NewMessage = "  " }]));
    }

    [Fact]
    public void An_option_is_written_only_for_a_fixup()
    {
        var pick = new RebaseTodoCommit(RebaseTodoAction.Pick, "abc", "first") { Option = "-C" };

        Assert.Equal("pick abc # first\n", service.Serialize([pick]));
        Assert.Equal("fixup -C abc # first\n", service.Serialize([pick with { Action = RebaseTodoAction.Fixup }]));
    }

    [Fact]
    public void A_configured_comment_prefix_skips_its_help_lines_and_a_hash_sign_subject_marker_is_still_removed()
    {
        var lines = service.Parse("pick abc # first\n; Rebase 1..2 onto 1\n;\n; Commands:\npick def # #7 second\n", ";");

        Assert.Equal(["first", "#7 second"], lines.Cast<RebaseTodoCommit>().Select(commit => commit.Subject));
    }
}
