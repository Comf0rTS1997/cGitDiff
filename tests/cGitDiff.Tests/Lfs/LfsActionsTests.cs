using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Lfs;
using cGitDiff.Tests.App;
using cGitDiff.Tests.RepoSettings;

namespace cGitDiff.Tests.Lfs;

public sealed class LfsActionsTests : IDisposable
{
    private static readonly RepoContext Repo = FakeWorkspace.MakeRepo("lfsrepo");

    private readonly RepoSettingsTestKit kit = new();
    private readonly FakeLfsService lfs = new();
    private readonly LfsActions actions;

    public LfsActionsTests()
    {
        kit.Workspace.Focus(Repo);
        actions = new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts);
    }

    public void Dispose()
    {
        kit.Dispose();
    }

    [Fact]
    public async Task Lock_locks_every_path_and_says_how_many()
    {
        await actions.LockAsync(Repo, ["a.psd", "b.psd"]);

        Assert.Equal(["lock a.psd", "lock b.psd"], lfs.Calls);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "Locked 2 files.");
    }

    [Fact]
    public async Task Unlock_releases_the_paths_without_a_force()
    {
        await actions.UnlockAsync(Repo, ["a.psd"]);

        Assert.Equal(["unlock a.psd"], lfs.Calls);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "Unlocked a.psd.");
    }

    [Fact]
    public async Task Force_unlock_asks_in_a_danger_dialog_that_names_the_owner_and_the_files()
    {
        kit.Dialogs.DangerResult = false;

        await actions.ForceUnlockAsync(Repo, [new LfsLockTarget("a.psd", "Alice")]);

        var request = Assert.Single(kit.Dialogs.Dangers);
        Assert.Contains("Alice", request.Consequence);
        Assert.Equal(["a.psd (Alice)"], request.Items);
        Assert.Empty(lfs.Calls);
    }

    [Fact]
    public async Task A_confirmed_force_unlock_passes_the_force_switch()
    {
        await actions.ForceUnlockAsync(Repo, [new LfsLockTarget("a.psd", "Alice")]);

        Assert.Equal(["force-unlock a.psd"], lfs.Calls);
    }

    [Fact]
    public async Task Track_runs_the_pattern_through_the_service_and_reminds_to_commit()
    {
        await actions.TrackAsync(Repo, "*.psd");

        Assert.Equal(["track *.psd"], lfs.Calls);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("Commit .gitattributes"));
    }

    [Fact]
    public async Task The_palette_track_prompt_refuses_an_empty_pattern_and_tracks_the_answer()
    {
        kit.Dialogs.PromptAnswer = " *.zip ";

        await actions.TrackPatternPromptedAsync();

        Assert.Equal(["track *.zip"], lfs.Calls);
        Assert.NotNull(kit.Dialogs.LastPromptValidate!(" "));
        Assert.Null(kit.Dialogs.LastPromptValidate!("*.zip"));
    }

    [Fact]
    public async Task The_palette_unlock_of_somebody_elses_lock_goes_through_the_force_dialog()
    {
        lfs.Locks.Add(new LfsLock("7", "art/logo.psd", "Alice", false, null));
        kit.Dialogs.PromptAnswer = @"art\logo.psd";

        await actions.UnlockPromptedAsync();

        Assert.Single(kit.Dialogs.Dangers);
        Assert.Equal(["force-unlock art/logo.psd"], lfs.Calls);
    }

    [Fact]
    public async Task The_palette_unlock_of_my_own_lock_needs_no_danger_dialog()
    {
        lfs.Locks.Add(new LfsLock("7", "art/logo.psd", "me", true, null));
        kit.Dialogs.PromptAnswer = "art/logo.psd";

        await actions.UnlockPromptedAsync();

        Assert.Empty(kit.Dialogs.Dangers);
        Assert.Equal(["unlock art/logo.psd"], lfs.Calls);
    }

    [Fact]
    public async Task The_palette_untrack_offers_each_tracked_pattern_with_its_file_and_untracks_the_pick()
    {
        var scripted = new ScriptedDialogs();
        scripted.ChoiceAnswers.Enqueue(1);
        lfs.Patterns.Add(new LfsPattern("*.psd", ".gitattributes", false));
        lfs.Patterns.Add(new LfsPattern("*.zip", "art/.gitattributes", false));
        var scriptedActions = new LfsActions(kit.Workspace, lfs, kit.Runner, scripted, kit.Toasts);

        await scriptedActions.UntrackPromptedAsync();

        ChoiceDialogRequest request = Assert.Single(scripted.Choices);
        Assert.Equal(["*.psd", "*.zip"], request.Choices.Select(choice => choice.Label));
        Assert.Equal([".gitattributes", "art/.gitattributes"], request.Choices.Select(choice => choice.Description));
        Assert.Contains("untrack *.zip in art/.gitattributes", lfs.Calls);
        Assert.DoesNotContain("untrack *.psd in .gitattributes", lfs.Calls);
    }

    [Fact]
    public async Task The_palette_untrack_with_nothing_tracked_only_says_so()
    {
        var scripted = new ScriptedDialogs();
        var scriptedActions = new LfsActions(kit.Workspace, lfs, kit.Runner, scripted, kit.Toasts);

        await scriptedActions.UntrackPromptedAsync();

        Assert.Empty(scripted.Choices);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("No pattern is tracked"));
    }

    [Fact]
    public async Task A_cancelled_untrack_choice_untracks_nothing()
    {
        var scripted = new ScriptedDialogs();
        lfs.Patterns.Add(new LfsPattern("*.psd", ".gitattributes", false));
        var scriptedActions = new LfsActions(kit.Workspace, lfs, kit.Runner, scripted, kit.Toasts);

        await scriptedActions.UntrackPromptedAsync();

        Assert.DoesNotContain(lfs.Calls, call => call.StartsWith("untrack"));
    }

    [Fact]
    public async Task A_cancelled_prompt_does_nothing()
    {
        kit.Dialogs.PromptAnswer = null;

        await actions.LockPromptedAsync();

        Assert.Empty(lfs.Calls);
    }
}
