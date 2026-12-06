using cGitDiff.AppModes;
using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Bisect;

/// <summary>The controller over the real service and a real repository, with only the window parts faked.</summary>
public sealed class BisectControllerRealGitTests : IDisposable
{
    private readonly BisectTestServices bisect = BisectTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly List<BisectController> controllers = [];

    public void Dispose()
    {
        controllers.ForEach(controller => controller.Dispose());
        repo.Dispose();
    }

    [Fact]
    public async Task The_whole_loop_from_the_first_question_to_ending_runs_over_real_git()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        repo.Write("f.txt", "my work\n");
        BisectWindow window = await OpenWindowAsync(bisect, repo);

        await window.Controller.StartBetweenAsync(ids[10], ids[0]);

        Assert.Equal(AppMode.Bisect, window.Gate.Mode);
        Assert.Equal(ids[5], window.Session.TestCommit);
        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));

        while (window.Controller.CanMark)
        {
            var next = BisectScenario.IsBad(repo, window.Session.TestCommit) ? window.Controller.BadCommand : window.Controller.GoodCommand;
            await next.ExecuteAsync(null);
        }

        Assert.Equal(ids[7], window.Session.State!.FirstBad);
        Assert.Contains(window.Toasts.Toasts, toast => toast.Kind == ToastKind.Success && toast.Text.StartsWith("Found it:", StringComparison.Ordinal));
        Assert.Empty(window.Dialogs.Errors);

        await window.Controller.EndAsync();

        Assert.Equal(AppMode.Normal, window.Gate.Mode);
        Assert.False(window.Session.IsActive);
        Assert.Equal("main", repo.Git("branch", "--show-current"));
        Assert.Equal("my work\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
        Assert.Contains(window.Toasts.Toasts, toast => toast.Text == "Bisect ended — back on main");
    }

    [Fact]
    public async Task A_bisect_ended_in_a_terminal_brings_the_stashed_changes_back_and_a_later_end_leaves_other_stashes_alone()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        repo.Write("f.txt", "my work\n");
        BisectWindow window = await OpenWindowAsync(bisect, repo);
        await window.Controller.StartFromAsync(ids[0], ids[10]);

        repo.Git("bisect", "reset");
        await window.Controller.RefreshAsync();

        Assert.Equal(AppMode.Normal, window.Gate.Mode);
        Assert.Equal("my work\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
        Assert.Contains(window.Toasts.Toasts, toast => toast.Text == "Your stashed changes are back");

        repo.Git("stash", "push", "--message", "kept for later");
        await window.Controller.StartFromAsync(ids[0], ids[10]);
        await window.Controller.EndAsync();

        Assert.Single(repo.Git("stash", "list").Split('\n'));
    }

    [Fact]
    public async Task A_second_window_that_opens_on_a_running_bisect_enters_bisect_mode()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 10, 7);
        BisectWindow first = await OpenWindowAsync(bisect, repo);
        await first.Controller.StartFromAsync(ids[0], ids[10]);

        BisectWindow afterRestart = await OpenWindowAsync(new BisectTestServices(new GitTestContext()), repo);

        Assert.Equal(AppMode.Bisect, afterRestart.Gate.Mode);
        Assert.Equal(first.Session.TestCommit, afterRestart.Session.TestCommit);
        Assert.True(afterRestart.Session.IsInRange(ids[10]));
        Assert.False(afterRestart.Session.IsInRange(ids[0]));
    }

    [Fact]
    public async Task A_pair_on_two_lines_of_history_is_refused_with_a_dialog()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 4, 3);
        repo.CheckoutDetached(ids[2].ToString());
        GitObjectId side = repo.CommitFile("side.txt", "side\n", "side");
        BisectWindow window = await OpenWindowAsync(bisect, repo);

        await window.Controller.StartBetweenAsync(side, ids[4]);

        Assert.Contains("not on one line of history", Assert.Single(window.Dialogs.Errors).Message);
        Assert.Equal(AppMode.Normal, window.Gate.Mode);
    }

    private async Task<BisectWindow> OpenWindowAsync(BisectTestServices services, TempRepo target)
    {
        var window = new BisectWindow(services);
        controllers.Add(window.Controller);
        window.Workspace.Focus(await services.OpenAsync(target));
        await window.Controller.RefreshAsync();
        return window;
    }

    private sealed class BisectWindow
    {
        public BisectWindow(BisectTestServices services)
        {
            Session = new BisectSession();
            Gate = new AppModeGate();
            Workspace = new FakeWorkspace();
            Dialogs = new FakeDialogService();
            Toasts = new FakeToastService();
            var runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
            Controller = new BisectController(services.Service, Session, Gate, Workspace, runner, Dialogs, Toasts, new FakeNavigator(), new FakeLogService());
        }

        public BisectSession Session { get; }

        public AppModeGate Gate { get; }

        public FakeWorkspace Workspace { get; }

        public FakeDialogService Dialogs { get; }

        public FakeToastService Toasts { get; }

        public BisectController Controller { get; }
    }
}
