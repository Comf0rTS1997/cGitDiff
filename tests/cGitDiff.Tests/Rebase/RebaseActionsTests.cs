using cGitDiff.AppModes;
using cGitDiff.Core.History;
using cGitDiff.Core.Rebase;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Rebase;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Tests.History;
using cGitDiff.Tests.Ops;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Rebase;

public sealed class RebaseActionsTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RebaseTestEditor editor = new();
    private readonly string settingsFolder = TempDirectory.Create("rebase-settings");
    private readonly SettingsHolder settings;
    private readonly FakeWorkspace workspace = new();
    private readonly RebaseScriptedDialogService dialogs = new();
    private readonly FakeToastService toasts = new();
    private readonly RebaseActions actions;
    private readonly AppModeGate gate = new();

    public RebaseActionsTests()
    {
        settings = new SettingsHolder(settingsFolder);
        var runner = new OperationRunner(workspace, dialogs, toasts, new FakeAutostash(), new FakeUiDispatcher());
        var todos = new RebaseTodoService();
        var service = new RebaseInteractiveService(ops.Context.Clients, ops.Runner, todos, editor.Options);
        var log = HistoryServiceHarness.Create(ops.Context).Service;
        actions = new RebaseActions(
            workspace,
            service,
            todos,
            log,
            new RepoRefService(ops.Context.Clients),
            runner,
            dialogs,
            new SafetyGuard(settings.Store, dialogs),
            toasts,
            new FakeUiDispatcher());
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(settingsFolder);
        editor.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Starting_from_a_commit_lists_it_and_every_commit_after_it_and_applies_the_dialog()
    {
        GitObjectId two = Commits()[1];
        workspace.Focus(await ops.OpenAsync(repo));
        dialogs.OnCustom = request =>
        {
            var model = Assert.IsType<RebaseTodoDialogViewModel>(request.Content);
            Assert.Equal(["two", "three", "four"], model.Rows.Select(row => row.Subject));
            model.MoveRow(0, 2);
        };

        await actions.StartFromCommitAsync(two);

        Assert.Equal("two\nfour\nthree\none", repo.Git("log", "--format=%s"));
        Assert.Contains(toasts.Toasts, toast => toast is { Kind: ToastKind.Success } && toast.Text == RebaseActions.DoneMessage);
        Assert.StartsWith("Interactive rebase · main onto ", Assert.Single(dialogs.Customs).Title);
    }

    [Fact]
    public async Task Starting_from_the_first_commit_of_the_history_uses_the_root_of_the_repository()
    {
        GitObjectId one = Commits()[0];
        workspace.Focus(await ops.OpenAsync(repo));
        dialogs.OnCustom = request => Assert.Equal(4, Assert.IsType<RebaseTodoDialogViewModel>(request.Content).Rows.Count);

        await actions.StartFromCommitAsync(one);

        Assert.Equal("four\nthree\ntwo\none", repo.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task Closing_the_dialog_changes_nothing_and_says_so()
    {
        GitObjectId two = Commits()[1];
        GitObjectId head = repo.Head;
        workspace.Focus(await ops.OpenAsync(repo));
        dialogs.CustomResult = false;

        await actions.StartFromCommitAsync(two);

        Assert.Equal(head, repo.Head);
        Assert.Contains(toasts.Toasts, toast => toast.Text == RebaseActions.CancelledMessage);
    }

    [Fact]
    public async Task A_protected_branch_asks_first_and_a_no_stops_everything()
    {
        GitObjectId two = Commits()[1];
        workspace.Focus(await ops.OpenAsync(repo));
        dialogs.ConfirmResult = false;

        await actions.StartFromCommitAsync(two);

        Assert.Contains("main", Assert.Single(dialogs.Confirms).Message);
        Assert.Empty(dialogs.Customs);
    }

    [Fact]
    public async Task A_commit_that_is_not_on_the_checked_out_branch_is_refused_with_a_plain_message()
    {
        Commits();
        repo.CheckoutNew("side");
        GitObjectId elsewhere = repo.CommitFile("side.txt", "s\n", "side only");
        repo.Checkout("main");
        workspace.Focus(await ops.OpenAsync(repo));

        await actions.StartFromCommitAsync(elsewhere);

        Assert.Equal(RebaseActions.NotOnBranchMessage, Assert.Single(dialogs.Errors).Message);
        Assert.Empty(dialogs.Customs);
    }

    [Fact]
    public async Task A_revision_with_no_commits_after_it_reports_nothing_to_rebase()
    {
        Commits();
        workspace.Focus(await ops.OpenAsync(repo));
        dialogs.PromptAnswer = "HEAD";

        await actions.StartFromPromptAsync();

        Assert.Contains(toasts.Toasts, toast => toast.Text == RebaseActions.NothingToRebaseMessage);
        Assert.Empty(dialogs.Customs);
    }

    [Fact]
    public async Task The_prompt_takes_a_revision_and_starts_the_dialog_for_the_commits_after_it()
    {
        Commits();
        workspace.Focus(await ops.OpenAsync(repo));
        dialogs.PromptAnswer = "HEAD~2";
        dialogs.OnCustom = request => Assert.Equal(["three", "four"], Assert.IsType<RebaseTodoDialogViewModel>(request.Content).Rows.Select(row => row.Subject));
        dialogs.CustomResult = false;

        await actions.StartFromPromptAsync();

        Assert.Single(dialogs.Customs);
    }

    [Fact]
    public async Task Cancelling_the_prompt_starts_nothing()
    {
        Commits();
        workspace.Focus(await ops.OpenAsync(repo));
        dialogs.PromptAnswer = null;

        await actions.StartFromPromptAsync();

        Assert.Empty(dialogs.Customs);
    }

    [Fact]
    public void Without_a_repository_the_actions_report_it_and_do_nothing()
    {
        Assert.False(actions.HasRepository);
        Assert.All(new RebasePaletteCommands(actions).GetCommands(), command => Assert.False(command.CheckAvailable()));
    }

    [Fact]
    public async Task The_palette_entry_is_not_bisect_safe_and_is_available_with_a_repository()
    {
        workspace.Focus(await ops.OpenAsync(repo));

        PaletteCommand command = Assert.Single(new RebasePaletteCommands(actions).GetCommands());

        Assert.Equal(RebasePaletteCommands.InteractiveId, command.Id);
        Assert.False(command.IsBisectSafe);
        Assert.True(command.CheckAvailable());
    }

    [Fact]
    public void The_commit_menu_offers_the_entry_for_one_commit_only()
    {
        Commits();
        var contributor = new RebaseCommitMenuContributor(actions, gate);
        var context = Context(repo.Head, repo.Head);

        var one = contributor.GetItems(context with { SelectedCommits = [repo.Head] });
        var two = contributor.GetItems(context);

        Assert.Equal(RebaseCommitMenuContributor.Header, Assert.Single(one).Header);
        Assert.Empty(two);
    }

    [Fact]
    public void While_bisecting_the_commit_menu_shows_the_item_disabled_with_the_reason()
    {
        Commits();
        var contributor = new RebaseCommitMenuContributor(actions, gate);
        gate.SetMode(AppMode.Bisect);

        MenuItemModel item = Assert.Single(contributor.GetItems(Context(repo.Head)));

        Assert.False(item.IsEnabled);
        Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason);
    }

    private MenuCommitContext Context(params GitObjectId[] selected)
    {
        return new MenuCommitContext(FakeWorkspace.MakeRepo("r"), selected, null);
    }

    private GitObjectId[] Commits()
    {
        return
        [
            repo.CommitFile("a.txt", "a\n", "one"),
            repo.CommitFile("b.txt", "b\n", "two"),
            repo.CommitFile("c.txt", "c\n", "three"),
            repo.CommitFile("d.txt", "d\n", "four"),
        ];
    }

    [Theory]
    [InlineData("main", "0123456789abcdef0123456789abcdef01234567^", "Interactive rebase · main onto 0123456^")]
    [InlineData("feature/x", "origin/main", "Interactive rebase · feature/x onto origin/main")]
    [InlineData(null, "HEAD~5", "Interactive rebase · HEAD onto HEAD~5")]
    public void The_dialog_title_names_the_branch_and_what_it_is_rebased_onto(string? branch, string onto, string expected)
    {
        var head = new RepoHeadInfo(branch, GitObjectId.Parse("0123456789abcdef0123456789abcdef01234567"));

        Assert.Equal(expected, RebaseActions.TitleFor(head, new RebaseBase(onto)));
        Assert.Equal("Interactive rebase · main onto the first commit", RebaseActions.TitleFor(new RepoHeadInfo("main", head.Id), RebaseBase.Root));
    }
}
