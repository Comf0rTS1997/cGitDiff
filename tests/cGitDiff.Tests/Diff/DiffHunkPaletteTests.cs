using cGitDiff.Diff;
using cGitDiff.Palette;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the verifier finding AC7 on the diff: stage, unstage and discard of the hunk at the caret are in the palette.</summary>
public sealed class DiffHunkPaletteTests : IDisposable
{
    private const int SecondHunk = 1;

    private readonly DiffViewModelHarness harness = new();
    private readonly FakeToastService toasts = new();

    public void Dispose()
    {
        harness.Dispose();
    }

    private PaletteCommand Command(string id)
    {
        var source = new DiffPaletteCommands(harness.Settings, harness.Active, toasts);
        return Assert.Single(source.GetCommands(), command => command.Id == id);
    }

    private async Task ShowAsync(DiffLocation location, bool staging)
    {
        harness.ViewModel.IsStagingMode = staging;
        await harness.LoadAsync(location);
        harness.Active.Activate(harness.ViewModel);
    }

    private void AssertToldWhy(string title, string reason)
    {
        (ToastKind kind, string text) = Assert.Single(toasts.Toasts);
        Assert.Equal(ToastKind.Info, kind);
        Assert.Equal($"{title} is unavailable. {reason}", text);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public void The_palette_lists_stage_unstage_and_discard_hunk_without_a_gesture_and_hides_them_in_bisect()
    {
        foreach ((string id, string title) in new[] { ("diff.stageHunk", "Stage hunk"), ("diff.unstageHunk", "Unstage hunk"), ("diff.discardHunk", "Discard hunk") })
        {
            PaletteCommand command = Command(id);

            Assert.Equal(title, command.Title);
            Assert.Null(command.Gesture);
            Assert.False(command.IsBisectSafe);
            Assert.True(command.CheckAvailable());
        }
    }

    [Fact]
    public async Task Stage_hunk_stages_the_hunk_at_the_caret_and_no_other()
    {
        await ShowAsync(harness.Unstaged, true);
        harness.ViewModel.SetCaretHunk(SecondHunk);

        Command("diff.stageHunk").Command.Execute(null);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Stage, DiffStagingScope.Hunk, DiffStagingTarget.Index), (request.Action, request.Scope, request.Target));
        Assert.Contains("+LINE 40", request.Patch);
        Assert.DoesNotContain("LINE 2", request.Patch);
        Assert.Empty(toasts.Toasts);
    }

    [Fact]
    public async Task Unstage_hunk_unstages_the_hunk_at_the_caret_of_a_staged_diff()
    {
        await ShowAsync(harness.Staged, true);
        harness.ViewModel.SetCaretHunk(0);

        Command("diff.unstageHunk").Command.Execute(null);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Unstage, DiffStagingScope.Hunk, DiffStagingTarget.Index, true), (request.Action, request.Scope, request.Target, request.ApplyReverse));
        Assert.Contains("LINE 2", request.Patch);
        Assert.DoesNotContain("LINE 40", request.Patch);
    }

    [Fact]
    public async Task Discard_hunk_asks_the_danger_confirm_first_and_then_raises_the_discard()
    {
        await ShowAsync(harness.Unstaged, true);
        harness.ViewModel.SetCaretHunk(SecondHunk);

        Command("diff.discardHunk").Command.Execute(null);

        (SafetyAction action, _) = Assert.Single(harness.Safety.Asked);
        Assert.Equal(SafetyAction.Discard, action);
        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Discard, DiffStagingScope.Hunk, DiffStagingTarget.WorkingTree), (request.Action, request.Scope, request.Target));
    }

    [Fact]
    public async Task A_declined_discard_hunk_changes_nothing()
    {
        await ShowAsync(harness.Unstaged, true);
        harness.ViewModel.SetCaretHunk(SecondHunk);
        harness.Safety.Answer = false;

        Command("diff.discardHunk").Command.Execute(null);

        Assert.Single(harness.Safety.Asked);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public void Without_a_diff_in_use_the_commands_say_why_and_do_nothing()
    {
        Command("diff.stageHunk").Command.Execute(null);

        AssertToldWhy("Stage hunk", DiffViewModel.NoDiffReason);
    }

    [Fact]
    public async Task With_the_caret_outside_every_hunk_the_commands_say_so_and_do_nothing()
    {
        await ShowAsync(harness.Unstaged, true);
        harness.ViewModel.SetCaretHunk(DiffViewModel.NoHunk);

        Command("diff.discardHunk").Command.Execute(null);

        AssertToldWhy("Discard hunk", "The caret is not inside a hunk; click a line of the hunk first.");
        Assert.Empty(harness.Safety.Asked);
    }

    [Fact]
    public async Task On_a_diff_that_cannot_stage_the_commands_say_it_is_read_only()
    {
        await ShowAsync(harness.Unstaged, false);
        harness.ViewModel.SetCaretHunk(0);

        Command("diff.stageHunk").Command.Execute(null);

        AssertToldWhy("Stage hunk", "This diff is read-only; hunks are staged, unstaged and discarded in the Changes view.");
    }

    [Fact]
    public async Task Stage_hunk_on_a_staged_diff_points_to_unstage_and_discard_hunk_on_a_staged_diff_says_to_unstage_first()
    {
        await ShowAsync(harness.Staged, true);
        harness.ViewModel.SetCaretHunk(0);

        Command("diff.stageHunk").Command.Execute(null);
        Command("diff.discardHunk").Command.Execute(null);

        Assert.Equal(["Stage hunk is unavailable. These changes are already staged; use Unstage hunk.", "Discard hunk is unavailable. Staged changes cannot be discarded; unstage the hunk first."], toasts.Toasts.Select(toast => toast.Text));
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task Unstage_hunk_on_an_unstaged_diff_points_to_stage_hunk()
    {
        await ShowAsync(harness.Unstaged, true);
        harness.ViewModel.SetCaretHunk(0);

        Command("diff.unstageHunk").Command.Execute(null);

        AssertToldWhy("Unstage hunk", "These changes are not staged; use Stage hunk.");
    }
}
