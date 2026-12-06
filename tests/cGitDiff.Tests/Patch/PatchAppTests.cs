using cGitDiff.AppModes;
using cGitDiff.Core.Patch;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Patch;
using cGitDiff.Platform;
using cGitDiff.Tests.RepoSettings;

namespace cGitDiff.Tests.Patch;

public sealed class PatchAppTests : IDisposable
{
    private readonly RepoSettingsTestKit kit = new();
    private readonly PatchService patches = new(GitTestContext.Shared.Clients, new RepoStateReader());
    private readonly FakeFileDialogs files = new();
    private readonly TempRepo source = TempRepo.Init();
    private readonly TempRepo target = TempRepo.Init();
    private readonly string patchFile;

    public PatchAppTests()
    {
        source.Write("a.txt", "one\ntwo\nthree\n").CommitFile("b.txt", "bee\n", "base");
        source.Write("a.txt", "one\nTWO\nthree\n").CommitFile("c.txt", "see\n", "change a, add c");
        target.Write("a.txt", "one\ntwo\nthree\n").CommitFile("b.txt", "bee\n", "base");
        patchFile = Path.Combine(source.Root, "change.patch");
        File.WriteAllText(patchFile, source.Git("format-patch", "-1", "--stdout") + "\n");
    }

    public void Dispose()
    {
        kit.Dispose();
        source.Dispose();
        target.Dispose();
    }

    private PatchActions CreateActions()
    {
        return new PatchActions(kit.Workspace, patches, kit.Refs, files, kit.Runner, kit.Dialogs, kit.Safety, kit.Toasts);
    }

    private PatchDialogViewModel CreateDialog(RepoContext repo)
    {
        return new PatchDialogViewModel(patches, files, repo, TimeSpan.Zero);
    }

    [Fact]
    public async Task The_dialog_starts_empty_and_asks_for_a_file()
    {
        RepoContext repo = await kit.OpenAsync(target);

        PatchDialogViewModel dialog = CreateDialog(repo);

        Assert.False(dialog.CanConfirm);
        Assert.Equal("Choose a patch file.", dialog.StatusText);
        Assert.True(dialog.IsWorkingTree);
    }

    [Fact]
    public async Task A_patch_that_fits_lists_its_files_and_enables_apply()
    {
        RepoContext repo = await kit.OpenAsync(target);
        PatchDialogViewModel dialog = CreateDialog(repo);

        dialog.PatchFile = patchFile;
        await dialog.CheckTask;

        Assert.True(dialog.CanConfirm);
        Assert.False(dialog.HasProblem);
        Assert.Equal(["a.txt", "c.txt"], dialog.Rows.Select(row => row.Path));
        Assert.Equal(["+1  -1", "+1  -0"], dialog.Rows.Select(row => row.ChangeText));
        Assert.Equal("The patch applies cleanly.", dialog.StatusText);
    }

    [Fact]
    public async Task A_patch_that_does_not_fit_shows_the_problem_and_keeps_apply_disabled()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await kit.OpenAsync(target);
        PatchDialogViewModel dialog = CreateDialog(repo);

        dialog.PatchFile = patchFile;
        await dialog.CheckTask;

        Assert.False(dialog.CanConfirm);
        Assert.True(dialog.HasProblem);
        Assert.Contains("a.txt", dialog.StatusText);
    }

    [Fact]
    public async Task Changing_the_target_checks_again_and_git_am_says_how_many_commits_the_patch_becomes()
    {
        RepoContext repo = await kit.OpenAsync(target);
        PatchDialogViewModel dialog = CreateDialog(repo);
        dialog.PatchFile = patchFile;
        await dialog.CheckTask;

        dialog.IsCommit = true;
        await dialog.CheckTask;

        Assert.Equal(PatchApplyMode.Commit, dialog.Mode);
        Assert.False(dialog.IsWorkingTree);
        Assert.True(dialog.CanConfirm);
        Assert.Equal("The patch applies cleanly and becomes 1 commit.", dialog.StatusText);
    }

    [Fact]
    public async Task For_git_am_the_dialog_counts_a_series_and_names_the_patch_that_does_not_fit()
    {
        source.CommitFile("b.txt", "BEE\n", "change b");
        string series = Path.Combine(source.Root, "series.mbox");
        File.WriteAllText(series, source.Git("format-patch", "-2", "--stdout") + "\n");
        RepoContext repo = await kit.OpenAsync(target);
        PatchDialogViewModel dialog = CreateDialog(repo);
        dialog.IsCommit = true;

        dialog.PatchFile = series;
        await dialog.CheckTask;

        Assert.True(dialog.CanConfirm);
        Assert.Equal("All 2 patches apply one after another and become 2 commits.", dialog.StatusText);

        target.CommitFile("b.txt", "something else\n", "diverge b");
        dialog.PatchFile = series + " ";
        dialog.PatchFile = series;
        await dialog.CheckTask;

        Assert.False(dialog.CanConfirm);
        Assert.True(dialog.HasProblem);
        Assert.StartsWith("Patch 2 of 2 (change b): ", dialog.StatusText);
    }

    [Fact]
    public async Task Clearing_the_file_goes_back_to_asking_for_one()
    {
        RepoContext repo = await kit.OpenAsync(target);
        PatchDialogViewModel dialog = CreateDialog(repo);
        dialog.PatchFile = patchFile;
        await dialog.CheckTask;

        dialog.PatchFile = string.Empty;

        Assert.False(dialog.CanConfirm);
        Assert.Empty(dialog.Rows);
        Assert.Equal("Choose a patch file.", dialog.StatusText);
    }

    [Fact]
    public async Task Browse_takes_the_picked_file_and_a_cancelled_picker_changes_nothing()
    {
        RepoContext repo = await kit.OpenAsync(target);
        PatchDialogViewModel dialog = CreateDialog(repo);
        files.OpenAnswer = patchFile;

        dialog.BrowseCommand.Execute(null);
        await dialog.CheckTask;

        Assert.Equal(patchFile, dialog.PatchFile);
        Assert.True(dialog.CanConfirm);

        files.OpenAnswer = null;
        dialog.BrowseCommand.Execute(null);

        Assert.Equal(patchFile, dialog.PatchFile);
    }

    [Fact]
    public async Task Apply_patch_runs_the_dialog_then_applies_the_chosen_file_to_the_working_tree()
    {
        await kit.OpenAsync(target);
        kit.Dialogs.FillCustom = content =>
        {
            var dialog = Assert.IsType<PatchDialogViewModel>(content);
            dialog.PatchFile = patchFile;
        };

        await CreateActions().ApplyPatchAsync();

        Assert.Equal("one\nTWO\nthree\n", File.ReadAllText(Path.Combine(target.Path, "a.txt")).ReplaceLineEndings("\n"));
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "Applied change.patch.");
    }

    [Fact]
    public async Task A_declined_dialog_applies_nothing()
    {
        await kit.OpenAsync(target);
        kit.Dialogs.CustomResult = false;

        await CreateActions().ApplyPatchAsync();

        Assert.Equal(string.Empty, target.Git("status", "--porcelain"));
        Assert.Empty(kit.Toasts.Toasts);
    }

    [Fact]
    public async Task Git_am_on_a_protected_branch_asks_first_and_stops_when_declined()
    {
        RepoContext repo = await kit.OpenAsync(target);
        kit.Dialogs.ConfirmResult = false;

        await CreateActions().ApplyAsync(repo, patchFile, PatchApplyMode.Commit);

        Assert.Single(kit.Dialogs.Confirms);
        Assert.Contains("main", kit.Dialogs.Confirms[0].Message);
        Assert.Equal("base", target.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Git_am_on_a_feature_branch_does_not_ask_and_commits()
    {
        target.CheckoutNew("feature");
        RepoContext repo = await kit.OpenAsync(target);

        await CreateActions().ApplyAsync(repo, patchFile, PatchApplyMode.Commit);

        Assert.Empty(kit.Dialogs.Confirms);
        Assert.Equal("change a, add c", target.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task A_git_am_that_stops_offers_to_abort_and_the_abort_restores_the_branch()
    {
        target.CheckoutNew("feature");
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        GitObjectId before = target.Head;
        RepoContext repo = await kit.OpenAsync(target);

        await CreateActions().ApplyAsync(repo, patchFile, PatchApplyMode.Commit);

        var offer = Assert.Single(kit.Dialogs.Confirms);
        Assert.Equal("Abort git am", offer.ConfirmText);
        RepoState after = await new RepoStateReader().ReadAsync(repo, CancellationToken.None);
        Assert.Equal(RepoStateKind.None, after.Kind);
        Assert.Equal(before, target.Head);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("git am was aborted"));
    }

    [Fact]
    public async Task Leaving_a_stopped_git_am_keeps_the_session_for_the_user()
    {
        target.CheckoutNew("feature");
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await kit.OpenAsync(target);
        kit.Dialogs.ConfirmResult = false;

        await CreateActions().ApplyAsync(repo, patchFile, PatchApplyMode.Commit);

        RepoState state = await new RepoStateReader().ReadAsync(repo, CancellationToken.None);
        Assert.Equal(RepoStateKind.Am, state.Kind);
    }

    [Fact]
    public async Task A_second_git_am_while_an_earlier_one_is_stopped_shows_the_reason_and_offers_no_abort()
    {
        target.CheckoutNew("feature");
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await kit.OpenAsync(target);
        kit.Dialogs.ConfirmResult = false;
        await CreateActions().ApplyAsync(repo, patchFile, PatchApplyMode.Commit);
        kit.Dialogs.Confirms.Clear();
        GitObjectId headDuringAm = target.Head;

        await CreateActions().ApplyAsync(repo, patchFile, PatchApplyMode.Commit);

        Assert.Empty(kit.Dialogs.Confirms);
        Assert.Contains("already in progress", Assert.Single(kit.Dialogs.Errors).Message);
        RepoState state = await new RepoStateReader().ReadAsync(repo, CancellationToken.None);
        Assert.Equal(RepoStateKind.Am, state.Kind);
        Assert.Equal(headDuringAm, target.Head);
    }

    [Fact]
    public async Task The_dialog_disables_apply_for_git_am_while_an_earlier_am_is_stopped()
    {
        target.CheckoutNew("feature");
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await kit.OpenAsync(target);
        await patches.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);
        PatchDialogViewModel dialog = CreateDialog(repo);
        dialog.IsCommit = true;

        dialog.PatchFile = patchFile;
        await dialog.CheckTask;

        Assert.False(dialog.CanConfirm);
        Assert.True(dialog.HasProblem);
        Assert.Contains("already in progress", dialog.StatusText);
    }

    [Fact]
    public async Task A_working_tree_patch_that_does_not_fit_shows_the_git_error_dialog()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await kit.OpenAsync(target);

        await CreateActions().ApplyAsync(repo, patchFile, PatchApplyMode.WorkingTree);

        Assert.Single(kit.Dialogs.Errors);
        Assert.Empty(kit.Toasts.Toasts);
    }

    [Fact]
    public async Task In_bisect_mode_the_menu_entry_is_disabled_with_the_reason_and_the_palette_command_is_not_bisect_safe()
    {
        RepoContext repo = await kit.OpenAsync(target);
        var gate = new AppModeGate();
        PatchActions actions = CreateActions();
        var contributor = new PatchShellMenuContributor(actions, gate);

        MenuItemModel normal = Assert.Single(contributor.GetItems(new MenuShellContext(repo)));
        Assert.True(normal.IsEnabled);
        Assert.Null(normal.DisabledReason);
        gate.SetMode(AppMode.Bisect);

        MenuItemModel inBisect = Assert.Single(contributor.GetItems(new MenuShellContext(repo)));
        Assert.False(inBisect.IsEnabled);
        Assert.Equal("Not available in bisect mode", inBisect.DisabledReason);
        PaletteCommand command = Assert.Single(new PatchPaletteCommands(actions).GetCommands());
        Assert.False(command.IsBisectSafe);
        Assert.Empty(new PatchShellMenuContributor(actions, new AppModeGate()).GetItems(new MenuShellContext(null)));
    }

    private sealed class FakeFileDialogs : IPlatformFileDialogService
    {
        public string? OpenAnswer { get; set; }

        public string? PickFolder(string title) => null;

        public string? PickFileToOpen(string title, string filter) => OpenAnswer;

        public string? PickFileToSave(string title, string suggestedName, string filter) => null;
    }
}
