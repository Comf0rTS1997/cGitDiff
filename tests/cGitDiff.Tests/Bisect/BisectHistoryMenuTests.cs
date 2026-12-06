using cGitDiff.AppModes;
using cGitDiff.Bisect;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Tests.History;
using cGitDiff.Tests.Shell;
using cGitDiff.Windowing;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

/// <summary>The bisect items inside History's real commit menu, in normal and in bisect mode.</summary>
public sealed class BisectHistoryMenuTests : IDisposable
{
    private readonly BisectControllerHost bisect = new();
    private readonly HistoryTestHost history = new(HistoryTestGraph.Linear(5));

    public BisectHistoryMenuTests()
    {
        bisect.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
    }

    public void Dispose()
    {
        history.Dispose();
        bisect.Dispose();
    }

    [Fact]
    public void In_normal_mode_the_bisect_entry_leads_the_menu_above_the_commit_actions()
    {
        IReadOnlyList<string> headers = Headers(Good, Middle);

        Assert.Equal("Bisect between these 2 commits…", headers[0]);
        Assert.Contains("Checkout", headers);
    }

    [Fact]
    public void In_bisect_mode_the_marks_copy_items_and_end_stay_enabled_and_the_commit_actions_are_disabled()
    {
        bisect.Session.Apply(Testing());
        history.Gate.SetMode(AppMode.Bisect);

        IReadOnlyList<MenuItemModel> items = Items(Middle);
        string[] bisectAndCopy = ["Mark good", "Mark bad", "Skip", "Copy SHA", "Copy message", "End bisect"];

        Assert.All(items.Where(item => bisectAndCopy.Contains(item.Header)), item => Assert.True(item.IsEnabled));
        Assert.Equal(bisectAndCopy.Length, items.Count(item => bisectAndCopy.Contains(item.Header)));
        Assert.All(items.Where(item => !bisectAndCopy.Contains(item.Header)), item => Assert.False(item.IsEnabled));
    }

    private IReadOnlyList<string> Headers(params GitObjectId[] selected)
    {
        return Items(selected).Select(item => item.Header).ToList();
    }

    private IReadOnlyList<MenuItemModel> Items(params GitObjectId[] selected)
    {
        var contributor = new BisectCommitMenuContributor(bisect.Session, bisect.Controller, bisect.Monitor, new WindowingPageAccess());
        var menu = new HistoryCommitMenu(history.Actions, history.Gate, [contributor]);
        var target = new HistoryCommitTarget(history.Repo, selected[0], "subject", false, HistoryRefIndex.Empty, null);
        return menu.Build(target, selected, "subject").Where(item => !item.IsSeparator).ToList();
    }
}
