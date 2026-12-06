using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Tests.History;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.Bisect;

/// <summary>The palette's Start bisect over the real History page view model: the selected commit is good and HEAD is bad.</summary>
public sealed class BisectStartFromHistoryTests : IDisposable
{
    private readonly HistoryTestHost history = new(HistoryTestGraph.Linear(5));
    private readonly FakeBisectService service = new();
    private readonly BisectController controller;

    public BisectStartFromHistoryTests()
    {
        GitObjectId head = HistoryTestGraph.IdOf("c0");
        LocalBranchInfo[] branches = [new("main", head, true, null, 0, 0, false, null, DateTimeOffset.UnixEpoch)];
        history.Refs.Refs = new RepoRefs(branches, [], [], new RepoHeadInfo("main", head), null);
        history.Navigator.CurrentPage = history.Model;
        service.Plan = BisectControllerHost.SamplePlan();
        service.Next = BisectTestStates.Testing();
        controller = new BisectController(service, new BisectSession(), history.Gate, history.Workspace, history.Runner, history.Dialogs, history.Toasts, history.Navigator, new FakeLogService());
    }

    public void Dispose()
    {
        controller.Dispose();
        history.Dispose();
    }

    [Fact]
    public async Task The_selected_commit_is_taken_as_good_and_head_as_bad()
    {
        await history.Model.ActivateAsync(null, CancellationToken.None);
        history.Model.SelectRow((HistoryRowViewModel)history.Model.Rows[2]!);

        await controller.StartCommand.ExecuteAsync(null);

        Assert.Equal(
            [$"plan {HistoryTestGraph.IdOf("c2")} {HistoryTestGraph.IdOf("c0")}", $"start {BisectControllerHost.SamplePlan().Good.Id} {BisectControllerHost.SamplePlan().Bad.Id}"],
            service.Calls);
    }

    [Fact]
    public async Task With_head_selected_there_is_nothing_to_start_from_so_the_user_is_asked()
    {
        await history.Model.ActivateAsync(null, CancellationToken.None);
        history.Model.SelectRow((HistoryRowViewModel)history.Model.Rows[0]!);

        await controller.StartCommand.ExecuteAsync(null);

        Assert.Empty(service.Calls);
    }
}
