using cGitDiff.AppModes;
using cGitDiff.Compare;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

/// <summary>The page view model over a real temp repository: real log, refs and remote services, fakes only for the UI.</summary>
public sealed class HistoryRealRepoTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly string folder = TempDirectory.Create("history-real");
    private readonly SettingsHolder settings;
    private readonly FakeWorkspace workspace = new();
    private readonly HistoryFakeNavigator navigator = new();
    private readonly FakeToastService toasts = new();
    private readonly FakeDialogService dialogs = new();
    private readonly FakeHistoryDiffService diffs = new();

    public HistoryRealRepoTests()
    {
        settings = new SettingsHolder(folder);
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(folder);
        repo.Dispose();
    }

    private async Task<HistoryViewModel> CreateAsync()
    {
        GitTestContext git = repo.Context;
        RepoContext context = await git.OpenAsync(repo.Path);
        workspace.Focus(context);
        var logs = new HistoryLogService(git.Clients, new HistoryDetailsReader(git.Clients, diffs), new HistoryReflogReader(git.Clients));
        var loader = new HistoryRepoInfoLoader(new RepoRefService(git.Clients), new RepoWorktreeReader(git.Clients), new HistoryRemoteLinkService(git.Clients));
        var gate = new AppModeGate();
        var dispatcher = new FakeUiDispatcher();
        var runner = new OperationRunner(workspace, dialogs, toasts, new FakeAutostash(), dispatcher);
        var safety = new SafetyGuard(settings.Store, dialogs);
        var actions = new HistoryCommitActions(
            RecordingProxy.Create<Core.Branch.IBranchService>(out _),
            RecordingProxy.Create<Core.Tag.ITagService>(out _),
            RecordingProxy.Create<Core.Merge.IMergeService>(out _),
            new RepoRefService(git.Clients),
            runner,
            safety,
            dialogs,
            toasts,
            new FakeClipboard(),
            new HistoryFakeLauncher(),
            new cGitDiff.Reflog.ReflogUndoActions(workspace, new HistoryFakeUndoService(), dialogs, safety, runner, toasts));
        var menu = new HistoryCommitMenu(actions, gate, []);
        var details = new HistoryDetailsViewModel(logs, diffs, HistoryDiffFactory.Create(diffs, settings.Store, safety, runner, new FakeClipboard(), new HistoryFakeLauncher()), gate, loader, actions, menu, new MenuFileAggregator([]), new CompareLauncher(RecordingProxy.Create<IWindowingService>(out _), workspace, logs, new CompareWindowRegistry()));

        return new HistoryViewModel(
            workspace,
            logs,
            loader,
            new HistoryFakeStatusService(),
            settings.Store,
            new WorkspaceViewState(settings.Store),
            navigator,
            new Core.Bisect.BisectInactiveSession(),
            gate,
            dispatcher,
            TimeProvider.System,
            details,
            menu,
            actions,
            [],
            RecordingProxy.Create<Windowing.IWindowingService>(out _),
            dialogs,
            toasts);
    }

    [Fact]
    public async Task The_page_lists_a_real_history_with_pills_and_opens_a_commit()
    {
        repo.CommitFile("a.txt", "1", "first");
        repo.Tag("v1");
        repo.CheckoutNew("feature");
        repo.CommitFile("f.txt", "f", "feature work");
        repo.Checkout("main");
        repo.CommitFile("m.txt", "m", "main work");
        repo.Merge("feature", true);
        repo.Git("remote", "add", "origin", "https://github.com/acme/tool.git");
        using HistoryViewModel model = await CreateAsync();

        await model.ActivateAsync(null, CancellationToken.None);
        await model.LoadTask;

        var rows = Enumerable.Range(0, model.Rows.Count).Select(index => (HistoryRowViewModel)model.Rows[index]!).ToList();
        Assert.Equal("Merge branch 'feature'", rows[0].Subject);
        Assert.Equal("first", rows[3].Subject);
        Assert.Equal(["feature work", "main work"], rows.Skip(1).Take(2).Select(row => row.Subject).Order().ToArray());
        Assert.True(rows[0].IsMerge);
        Assert.True(rows[0].IsHead);
        Assert.Equal("main", rows[0].VisiblePills[0].Text);
        Assert.Equal("v1", rows[3].VisiblePills[0].Text);
        Assert.Equal(2, model.GraphLaneCount);
        Assert.Equal("4 commits", model.StatusText);

        HistoryRowViewModel mainWork = rows.Single(row => row.Subject == "main work");
        model.SelectRow(mainWork);
        await HistoryTestHost.WaitUntilAsync(() => model.Details.Title == "main work" && !model.Details.IsLoading);

        Assert.Equal("Test User <test@example.com>", model.Details.AuthorText);
        Assert.Single(model.Details.Parents);
        Assert.Contains("Open on remote", model.BuildCommitMenu(mainWork).Select(item => item.Header));
    }

    [Fact]
    public async Task A_new_repository_without_commits_says_so_instead_of_failing()
    {
        using HistoryViewModel model = await CreateAsync();

        await model.ActivateAsync(null, CancellationToken.None);
        await model.LoadTask;

        Assert.True(model.IsEmpty);
        Assert.Null(model.LoadError);
        Assert.Equal("No commits yet", model.EmptyText);
    }

    [Fact]
    public async Task A_commit_only_the_reflog_keeps_opens_with_its_own_ancestry_and_the_extra_tip_ends_with_the_scope()
    {
        repo.CommitFile("a.txt", "1", "kept");
        GitObjectId lost = repo.CommitFile("b.txt", "2", "about to be lost");
        repo.Git("reset", "--hard", "HEAD~1");
        using HistoryViewModel model = await CreateAsync();
        await model.ActivateAsync(null, CancellationToken.None);
        await model.LoadTask;
        Assert.False(await model.GoToCommitAsync(lost));

        Assert.True(await model.GoToUnreachableCommitAsync(lost));
        await model.LoadTask;

        Assert.Equal(HistoryScopeKind.AllRefs, model.Scope);
        Assert.Equal(2, model.Rows.Count);
        await HistoryTestHost.WaitUntilAsync(() => model.Details.Title == "about to be lost" && !model.Details.IsLoading);

        model.Scope = HistoryScopeKind.CurrentBranch;
        await model.LoadTask;
        model.Scope = HistoryScopeKind.AllRefs;
        await model.LoadTask;

        Assert.Single(model.Rows);
        Assert.False(await model.GoToCommitAsync(lost));
    }

    [Fact]
    public async Task A_search_in_a_real_repository_finds_the_message_and_the_all_refs_scope_adds_other_branches()
    {
        repo.CommitFile("a.txt", "1", "first");
        repo.CheckoutNew("side");
        repo.CommitFile("s.txt", "s", "needle in a side commit");
        repo.Checkout("main");
        using HistoryViewModel model = await CreateAsync();
        await model.ActivateAsync(null, CancellationToken.None);
        await model.LoadTask;
        Assert.Single(model.Rows);

        model.Scope = HistoryScopeKind.AllRefs;
        await HistoryTestHost.WaitUntilAsync(() => model.Rows.Count == 2);
        model.SearchText = "NEEDLE";
        await model.SearchNowCommand.ExecuteAsync(null);
        await model.LoadTask;

        Assert.Single(model.Rows);
        Assert.Equal("needle in a side commit", ((HistoryRowViewModel)model.Rows[0]!).Subject);
        Assert.True(model.IsFiltered);
    }
}
