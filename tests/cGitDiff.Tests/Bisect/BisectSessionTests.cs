using cGitDiff.Core.Bisect;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectSessionTests
{
    [Fact]
    public void A_new_session_is_not_active_and_knows_no_commit()
    {
        var session = new BisectSession();

        Assert.False(session.IsActive);
        Assert.True(session.TestCommit.IsEmpty);
        Assert.False(session.IsInRange(Bad));
        Assert.Equal(BisectMark.None, session.MarkOf(Bad));
    }

    [Fact]
    public void An_applied_state_drives_the_range_the_marks_and_the_test_commit()
    {
        var session = new BisectSession();

        session.Apply(Testing());

        Assert.True(session.IsActive);
        Assert.Equal(Test, session.TestCommit);
        Assert.True(session.IsInRange(Middle));
        Assert.True(session.IsInRange(Bad));
        Assert.False(session.IsInRange(Good));
        Assert.False(session.IsInRange(Outside));
        Assert.Equal(BisectMark.Good, session.MarkOf(Good));
        Assert.Equal(BisectMark.Skipped, session.MarkOf(Skipped));
        Assert.Equal(BisectMark.Testing, session.MarkOf(Test));
        Assert.Equal(BisectMark.Bad, session.MarkOf(Bad));
        Assert.Equal(BisectMark.None, session.MarkOf(Middle));
    }

    [Fact]
    public void The_bad_commit_is_the_first_bad_one_once_it_is_found()
    {
        var session = new BisectSession();

        session.Apply(Found());

        Assert.Equal(BisectMark.FirstBad, session.MarkOf(Bad));
        Assert.True(session.TestCommit.IsEmpty);
        Assert.Equal(Bad, session.State!.FirstBad);
    }

    [Fact]
    public void Changed_is_raised_when_the_session_starts_changes_and_ends_but_not_for_an_equal_state()
    {
        var session = new BisectSession();
        int raised = 0;
        session.Changed += (_, _) => raised++;

        session.Apply(Testing());
        session.Apply(Testing());
        session.Apply(Testing() with { Test = Middle });
        session.Apply(null);
        session.Apply(null);

        Assert.Equal(3, raised);
        Assert.False(session.IsActive);
    }

    [Fact]
    public void Only_a_testing_session_lets_a_candidate_other_than_the_bad_one_be_marked()
    {
        BisectState state = Testing();

        Assert.True(state.CanMark(Middle));
        Assert.True(state.CanMark(Test));
        Assert.False(state.CanMark(Bad));
        Assert.False(state.CanMark(Good));
        Assert.False(SkippedOnly().CanMark(Middle));
        Assert.False(Found().CanMark(Middle));
    }
}
