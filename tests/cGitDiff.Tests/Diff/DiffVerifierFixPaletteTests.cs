using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Palette;
using cGitDiff.Safety;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the verifier finding AC7 on the diff: every line action and find are reachable from the palette.</summary>
public sealed class DiffVerifierFixPaletteTests : IDisposable
{
    private readonly DiffViewModelHarness harness = new();
    private readonly FakeToastService toasts = new();

    public void Dispose()
    {
        harness.Dispose();
    }

    private IReadOnlyList<PaletteCommand> Commands()
    {
        return new DiffPaletteCommands(harness.Settings, harness.Active, toasts).GetCommands();
    }

    private PaletteCommand Command(string id)
    {
        return Assert.Single(Commands(), command => command.Id == id);
    }

    private async Task ShowStagingAsync()
    {
        harness.ViewModel.IsStagingMode = true;
        await harness.LoadAsync(harness.Unstaged);
        harness.Active.Activate(harness.ViewModel);
    }

    [Fact]
    public void The_diff_offers_a_palette_command_for_discarding_selected_lines_without_a_gesture()
    {
        PaletteCommand discard = Command("diff.discardLines");

        Assert.Equal("Discard selected lines", discard.Title);
        Assert.Null(discard.Gesture);
        Assert.False(discard.IsBisectSafe);
    }

    [Fact]
    public async Task Discard_lines_is_only_available_while_lines_are_selected_on_an_unstaged_diff()
    {
        await ShowStagingAsync();
        PaletteCommand discard = Command("diff.discardLines");
        Assert.False(discard.CheckAvailable());

        harness.ViewModel.SelectLine(0, 2, false);

        Assert.True(discard.CheckAvailable());
        Assert.True(Command("diff.stageLines").CheckAvailable());
        Assert.False(Command("diff.unstageLines").CheckAvailable());
    }

    [Fact]
    public async Task Running_discard_lines_from_the_palette_asks_the_safety_guard_and_raises_the_discard()
    {
        await ShowStagingAsync();
        harness.ViewModel.SelectLine(0, 2, false);

        Command("diff.discardLines").Command.Execute(null);

        (SafetyAction action, _) = Assert.Single(harness.Safety.Asked);
        Assert.Equal(SafetyAction.Discard, action);
        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Discard, DiffStagingScope.Lines, DiffStagingTarget.WorkingTree), (request.Action, request.Scope, request.Target));
    }

    [Fact]
    public async Task Declining_the_palette_discard_changes_nothing()
    {
        await ShowStagingAsync();
        harness.ViewModel.SelectLine(0, 2, false);
        harness.Safety.Answer = false;

        Command("diff.discardLines").Command.Execute(null);

        Assert.Single(harness.Safety.Asked);
        Assert.Empty(harness.Requests);
        Assert.True(harness.ViewModel.HasSelection);
    }

    [Fact]
    public async Task Find_is_in_the_palette_without_a_gesture_and_asks_the_active_diff_to_open_its_find_bar()
    {
        await ShowStagingAsync();
        int requests = 0;
        harness.ViewModel.FindRequested += (_, _) => requests++;
        PaletteCommand find = Command("diff.find");

        Assert.Null(find.Gesture);
        Assert.True(find.CheckAvailable());
        find.Command.Execute(null);

        Assert.Equal(1, requests);
    }

    [Fact]
    public void No_diff_palette_command_claims_a_gesture_except_the_layout_toggle()
    {
        Assert.Equal(["diff.toggleLayout"], Commands().Where(command => command.Gesture is not null).Select(command => command.Id));
    }
}
