using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.RichText;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using Wpf.Ui.Controls;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectStateBarSourceTests : IDisposable
{
    private readonly BisectControllerHost host = new();
    private readonly ManualTimeProvider time = new() { Now = BadTime.AddHours(3) };
    private readonly BisectStateBarSource source;

    public BisectStateBarSourceTests()
    {
        source = new BisectStateBarSource(host.Session, host.Controller, new FakeUiDispatcher(), time);
    }

    public void Dispose()
    {
        source.Dispose();
        host.Dispose();
    }

    [Fact]
    public void Without_a_bisect_there_is_no_bar()
    {
        Assert.Empty(source.Entries);
        Assert.Empty(source.Build(null));
    }

    [Fact]
    public void While_testing_the_bar_asks_for_a_verdict_and_offers_to_end()
    {
        ShellStateBarEntry entry = Assert.Single(source.Build(Testing()));

        Assert.Equal(ShellStateBarSeverity.Warning, entry.Severity);
        Assert.Equal("Bisect mode — testing 3000000 under test. Build and try it, then mark it. About 1 more step.", entry.Text);
        Assert.Equal(["Good", "Bad", "Skip", "End bisect"], entry.Actions.Select(action => action.Label));
        Assert.All(entry.Actions, action => Assert.False(string.IsNullOrEmpty(action.ToolTip)));
        Assert.Same(host.Controller.GoodCommand, entry.Actions[0].Command);
        Assert.Same(host.Controller.BadCommand, entry.Actions[1].Command);
        Assert.Same(host.Controller.SkipCommand, entry.Actions[2].Command);
        Assert.Same(host.Controller.EndCommand, entry.Actions[3].Command);
    }

    [Fact]
    public void The_bars_hold_their_styled_runs_next_to_the_plain_text()
    {
        ShellStateBarEntry testing = Assert.Single(source.Build(Testing()));
        ShellStateBarEntry found = Assert.Single(source.Build(Found()));

        Assert.Equal(testing.Text, testing.Rich.ToPlain());
        Assert.Equal(RichTextRunStyle.Bold, testing.Rich.Runs[0].Style);
        Assert.Equal(found.Text, found.Rich.ToPlain());
        Assert.Equal(RichTextRunStyle.Bold | RichTextRunStyle.Mono, found.Rich.Runs[0].Style);
    }

    [Fact]
    public void Good_and_Bad_carry_a_check_and_a_cross_and_Skip_and_End_are_subtle()
    {
        ShellStateBarEntry entry = Assert.Single(source.Build(Testing()));

        Assert.Equal([SymbolRegular.Checkmark24, SymbolRegular.Dismiss24, null, null], entry.Actions.Select(action => action.Icon));
        Assert.Equal(
            [ShellStateBarActionAppearance.Default, ShellStateBarActionAppearance.Default, ShellStateBarActionAppearance.Subtle, ShellStateBarActionAppearance.Subtle],
            entry.Actions.Select(action => action.Appearance));
    }

    [Fact]
    public void Once_found_the_bar_names_the_first_bad_commit_and_makes_end_the_main_button()
    {
        ShellStateBarEntry entry = Assert.Single(source.Build(Found()));

        Assert.Equal(ShellStateBarSeverity.Informational, entry.Severity);
        Assert.Equal("5000000 is the first bad commit — the bad one · Ada, 3 hours ago", entry.Text);
        Assert.Equal(["Show commit", "End bisect"], entry.Actions.Select(action => action.Label));
        Assert.True(entry.Actions[1].IsAccent);
        Assert.False(entry.Actions[0].IsAccent);
    }

    [Fact]
    public void With_only_skipped_commits_left_the_bar_lists_them()
    {
        ShellStateBarEntry entry = Assert.Single(source.Build(SkippedOnly()));

        Assert.Equal(ShellStateBarSeverity.Warning, entry.Severity);
        Assert.Equal("Only skipped commits are left — the first bad commit is one of 2000000, 5000000.", entry.Text);
        Assert.Equal(["Show commit", "End bisect"], entry.Actions.Select(action => action.Label));
    }

    [Fact]
    public void The_bar_sorts_above_the_shells_own_bars()
    {
        ShellStateBarEntry entry = Assert.Single(source.Build(Testing()));

        Assert.True(entry.Order < 0);
    }

    [Fact]
    public void The_entries_follow_the_session_and_say_so()
    {
        int raised = 0;
        source.Changed += (_, _) => raised++;

        host.Session.Apply(Testing());
        Assert.Single(source.Entries);

        host.Session.Apply(Found());
        Assert.Contains("first bad commit", Assert.Single(source.Entries).Text, StringComparison.Ordinal);

        host.Session.Apply(null);
        Assert.Empty(source.Entries);
        Assert.Equal(3, raised);
    }
}
