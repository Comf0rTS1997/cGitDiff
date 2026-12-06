using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Undo;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Reflog;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Pickers;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Reflog;

public sealed class ReflogUndoActionsTests : IDisposable
{
    private readonly ReflogTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task Undo_shows_what_will_run_then_moves_the_branch_back_and_says_what_it_undid()
    {
        var first = host.Repo.CommitFile("a.txt", "one\n", "first");
        host.Repo.CommitFile("a.txt", "two\n", "second");
        await host.OpenAsync();

        await host.Undo.UndoLastAsync();

        var confirm = Assert.Single(host.Dialogs.Confirms);
        Assert.Contains($"git reset --soft {first}", confirm.Message);
        Assert.Contains("commit: second", confirm.Message);
        Assert.Equal(first, host.Repo.Head);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Success && toast.Text.StartsWith("Undone:"));
        Assert.Empty(host.Dialogs.Dangers);
    }

    [Fact]
    public async Task Declining_the_confirmation_changes_nothing()
    {
        host.Repo.CommitFile("a.txt", "one\n", "first");
        var second = host.Repo.CommitFile("a.txt", "two\n", "second");
        await host.OpenAsync();
        host.Dialogs.ConfirmResult = false;

        await host.Undo.UndoLastAsync();

        Assert.Equal(second, host.Repo.Head);
        Assert.Empty(host.Toasts.Toasts);
    }

    [Theory]
    [InlineData(true, "reset --keep abc")]
    [InlineData(false, "reset --hard abc")]
    public async Task A_plan_that_discards_work_uses_the_danger_dialog_and_lists_the_commands(bool discardsChanges, string command)
    {
        await host.OpenAsync();
        var fake = new FakeUndoService(new UndoPlan(UndoKind.Reset, "Move main back.", [new UndoStep(command.Split(' '))], discardsChanges));

        await Create(fake).UndoLastAsync();

        var danger = Assert.Single(host.Dialogs.Dangers);
        Assert.Contains("discarded", danger.Consequence);
        Assert.Equal([$"git {command}"], danger.Items);
        Assert.Empty(host.Dialogs.Confirms);
        Assert.Equal(1, fake.Undone);
    }

    [Fact]
    public async Task Declining_the_danger_dialog_runs_nothing()
    {
        await host.OpenAsync();
        host.Dialogs.DangerResult = false;
        var fake = new FakeUndoService(new UndoPlan(UndoKind.Reset, "Move main back.", [new UndoStep(["reset", "--hard", "abc"])], true));

        await Create(fake).UndoLastAsync();

        Assert.Equal(0, fake.Undone);
        Assert.Empty(host.Toasts.Toasts);
    }

    [Fact]
    public async Task With_nothing_to_undo_a_toast_says_so_and_no_dialog_opens()
    {
        await host.OpenAsync();

        await host.Undo.UndoLastAsync();

        Assert.Equal((ToastKind.Info, ReflogUndoActions.NothingToUndoMessage), Assert.Single(host.Toasts.Toasts));
        Assert.Empty(host.Dialogs.Confirms);
        Assert.Empty(host.Dialogs.Dangers);
    }

    [Fact]
    public async Task Without_a_repository_undo_does_nothing()
    {
        await host.Undo.UndoLastAsync();

        Assert.False(host.Undo.HasRepository);
        Assert.Empty(host.Toasts.Toasts);
    }

    [Fact]
    public async Task The_palette_undo_is_ctrl_z_outside_text_fields_and_not_bisect_safe()
    {
        host.Repo.CommitFile("a.txt", "one\n", "first");
        await host.OpenAsync();
        var palette = new ReflogPaletteCommands(host.Undo, host.Workspace, new FakePickerWindows());

        var commands = palette.GetCommands();
        PaletteCommand undo = Assert.Single(commands, command => command.Id == ReflogPaletteCommands.UndoId);
        PaletteCommand show = Assert.Single(commands, command => command.Id == ReflogPaletteCommands.ShowId);

        Assert.Equal(Key.Z, undo.Gesture?.Key);
        Assert.Equal(ModifierKeys.Control, undo.Gesture?.Modifiers);
        Assert.True(undo.IsSuppressedInTextInput);
        Assert.False(undo.IsBisectSafe);
        Assert.False(show.IsBisectSafe);
        Assert.True(undo.CheckAvailable());
        Assert.True(show.CheckAvailable());
    }

    [Fact]
    public async Task The_shell_menu_offers_undo_and_the_reflog_and_shows_them_disabled_with_the_reason_while_bisecting()
    {
        var repo = await host.OpenAsync();
        var gate = new AppModeGate();
        var contributor = new ReflogShellMenuContributor(host.Undo, new FakePickerWindows(), gate);

        var items = contributor.GetItems(new MenuShellContext(repo));
        gate.SetMode(AppMode.Bisect);
        var duringBisect = contributor.GetItems(new MenuShellContext(repo));

        Assert.Equal(["Undo last operation", "Show reflog…"], items.Select(item => item.Header));
        Assert.All(items, item => Assert.True(item.IsEnabled));
        Assert.Equal(["Undo last operation", "Show reflog…"], duringBisect.Select(item => item.Header));
        Assert.All(duringBisect, item => Assert.False(item.IsEnabled));
        Assert.All(duringBisect, item => Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason));
        Assert.Empty(new ReflogShellMenuContributor(host.Undo, new FakePickerWindows(), new AppModeGate()).GetItems(new MenuShellContext(null)));
    }

    private ReflogUndoActions Create(IUndoService undo)
    {
        return new ReflogUndoActions(host.Workspace, undo, host.Dialogs, host.Safety, host.Runner, host.Toasts);
    }

    private sealed class FakeUndoService : IUndoService
    {
        private readonly UndoPlan? plan;

        public FakeUndoService(UndoPlan? plan)
        {
            this.plan = plan;
        }

        public int Undone { get; private set; }

        public Task<UndoPlan?> GetPlanAsync(RepoContext repo, CancellationToken cancellationToken)
        {
            return Task.FromResult(plan);
        }

        public Task UndoAsync(RepoContext repo, UndoPlan plan, CancellationToken cancellationToken)
        {
            Undone++;
            return Task.CompletedTask;
        }
    }
}
