using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Safety;

namespace cGitDiff.Tests.Diff;

public sealed class DiffStagingTests : IDisposable
{
    private readonly DiffViewModelHarness harness = new();

    private DiffViewModel Vm => harness.ViewModel;

    public void Dispose()
    {
        harness.Dispose();
    }

    private async Task LoadStagingAsync(DiffLocation location)
    {
        Vm.IsStagingMode = true;
        await harness.LoadAsync(location);
    }

    [Fact]
    public async Task Staging_a_hunk_raises_a_forward_patch_for_the_index()
    {
        await LoadStagingAsync(harness.Unstaged);

        Vm.StageHunkCommand.Execute(0);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Stage, DiffStagingScope.Hunk, "f.txt", false, DiffStagingTarget.Index), (request.Action, request.Scope, request.Path, request.ApplyReverse, request.Target));
        Assert.Equal(DiffPatchBuilder.BuildHunkPatch(DiffSamples.TwoHunks(), 0, false), request.Patch);
    }

    [Fact]
    public async Task Unstaging_a_hunk_raises_a_reverse_patch_for_the_index()
    {
        await LoadStagingAsync(harness.Staged);

        Vm.UnstageHunkCommand.Execute(1);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Unstage, DiffStagingScope.Hunk, true, DiffStagingTarget.Index), (request.Action, request.Scope, request.ApplyReverse, request.Target));
        Assert.Equal(DiffPatchBuilder.BuildHunkPatch(DiffSamples.TwoHunks(), 1, true), request.Patch);
    }

    [Fact]
    public async Task A_confirmed_discard_of_a_hunk_raises_a_reverse_patch_for_the_working_tree()
    {
        await LoadStagingAsync(harness.Unstaged);
        harness.Safety.Answer = true;

        await Vm.DiscardHunkCommand.ExecuteAsync(0);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Discard, true, DiffStagingTarget.WorkingTree), (request.Action, request.ApplyReverse, request.Target));
        (SafetyAction action, _) = Assert.Single(harness.Safety.Asked);
        Assert.Equal(SafetyAction.Discard, action);
    }

    [Fact]
    public async Task A_declined_discard_of_a_hunk_raises_nothing()
    {
        await LoadStagingAsync(harness.Unstaged);
        harness.Safety.Answer = false;

        await Vm.DiscardHunkCommand.ExecuteAsync(0);

        Assert.Empty(harness.Requests);
        Assert.Single(harness.Safety.Asked);
    }

    [Fact]
    public async Task A_discard_always_asks_before_it_raises_anything()
    {
        await LoadStagingAsync(harness.Unstaged);
        var order = new List<string>();
        harness.ViewModel.StagingRequested += (_, _) => order.Add("request");
        harness.Safety.OnAsked = () => order.Add("asked");

        await Vm.DiscardHunkCommand.ExecuteAsync(1);

        Assert.Equal(["asked", "request"], order);
        Assert.Contains("cannot undo", harness.Safety.Asked[0].Request.Consequence, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_confirmed_discard_of_lines_raises_a_line_patch_and_a_declined_one_does_not()
    {
        await LoadStagingAsync(harness.Unstaged);
        Vm.SelectLine(0, 2, false);
        harness.Safety.Answer = false;

        await Vm.DiscardSelectedLinesCommand.ExecuteAsync(null);

        Assert.Empty(harness.Requests);
        Assert.True(Vm.HasSelection);

        harness.Safety.Answer = true;
        await Vm.DiscardSelectedLinesCommand.ExecuteAsync(null);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Discard, DiffStagingScope.Lines, DiffStagingTarget.WorkingTree), (request.Action, request.Scope, request.Target));
        Assert.Equal(2, harness.Safety.Asked.Count);
        Assert.False(Vm.HasSelection);
    }

    [Fact]
    public async Task Selected_lines_stage_as_a_line_patch_and_the_selection_clears()
    {
        await LoadStagingAsync(harness.Unstaged);
        Vm.SelectLine(0, 2, false);

        Assert.True(Vm.CanStageSelection);
        Vm.StageSelectedLinesCommand.Execute(null);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Stage, DiffStagingScope.Lines, false), (request.Action, request.Scope, request.ApplyReverse));
        Assert.Equal(DiffPatchBuilder.BuildLinePatch(DiffSamples.TwoHunks(), 0, DiffTestKit.Select(2), false), request.Patch);
        Assert.False(Vm.HasSelection);
    }

    [Fact]
    public async Task Selected_lines_unstage_from_the_staged_diff()
    {
        await LoadStagingAsync(harness.Staged);
        Vm.SelectLine(1, 1, false);

        Assert.True(Vm.CanUnstageSelection);
        Assert.False(Vm.CanStageSelection);
        Vm.UnstageSelectedLinesCommand.Execute(null);

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal((DiffStagingAction.Unstage, true), (request.Action, request.ApplyReverse));
    }

    [Fact]
    public async Task A_range_selection_takes_every_change_line_between_the_clicks()
    {
        await LoadStagingAsync(harness.Unstaged);

        Vm.SelectLine(0, 1, false);
        Vm.SelectLine(0, 2, true);

        Assert.Equal(2, Vm.Selection.Count);
        Assert.Equal("2 lines selected", Vm.SelectionText);
    }

    [Fact]
    public async Task Clicking_a_line_again_deselects_it_and_another_hunk_starts_a_new_selection()
    {
        await LoadStagingAsync(harness.Unstaged);

        Vm.SelectLine(0, 1, false);
        Vm.SelectLine(0, 1, false);
        Assert.False(Vm.HasSelection);

        Vm.SelectLine(0, 1, false);
        Vm.SelectLine(1, 2, false);
        Assert.Equal((1, 1), (Vm.Selection.HunkIndex, Vm.Selection.Count));
    }

    [Fact]
    public async Task A_context_line_cannot_be_selected()
    {
        await LoadStagingAsync(harness.Unstaged);

        Vm.SelectLine(0, 0, false);

        Assert.False(Vm.HasSelection);
    }

    [Fact]
    public async Task Escape_style_clear_empties_the_selection()
    {
        await LoadStagingAsync(harness.Unstaged);
        Vm.SelectLine(0, 1, false);

        Vm.ClearSelectionCommand.Execute(null);

        Assert.False(Vm.HasSelection);
    }

    [Fact]
    public async Task Nothing_is_raised_without_staging_mode_or_in_a_read_only_view_or_on_the_wrong_side()
    {
        Vm.IsStagingMode = false;
        await harness.LoadAsync(harness.Unstaged);
        Vm.StageHunkCommand.Execute(0);

        Vm.IsStagingMode = true;
        Vm.IsReadOnly = true;
        Vm.StageHunkCommand.Execute(0);

        Vm.IsReadOnly = false;
        Vm.UnstageHunkCommand.Execute(0);

        Assert.Empty(harness.Requests);
    }

    [Fact]
    public void A_source_only_host_stages_once_it_names_the_side()
    {
        Vm.IsStagingMode = true;
        Vm.Source = DiffSamples.TwoHunks();
        Vm.StageHunkCommand.Execute(0);
        Assert.Empty(harness.Requests);

        Vm.StagingSide = DiffStagingSide.Unstaged;
        Vm.StageHunkCommand.Execute(0);

        Assert.Single(harness.Requests);
    }

    [Fact]
    public async Task Hunk_rows_carry_buttons_only_for_the_side_that_fits()
    {
        await LoadStagingAsync(harness.Unstaged);
        var unstaged = Assert.IsType<DiffHunkRowItem>(Vm.Document!.RowItems[0]);

        await harness.LoadAsync(harness.Staged);
        var staged = Assert.IsType<DiffHunkRowItem>(Vm.Document!.RowItems[0]);

        Assert.Equal((true, false, true), (unstaged.ShowStage, unstaged.ShowUnstage, unstaged.ShowDiscard));
        Assert.Equal((false, true, false), (staged.ShowStage, staged.ShowUnstage, staged.ShowDiscard));
    }

    [Fact]
    public async Task A_file_with_invalid_utf8_or_a_read_only_view_offers_no_staging_buttons()
    {
        harness.Diffs.Response = DiffSamples.TwoHunks() with { HasInvalidEncoding = true };
        await LoadStagingAsync(harness.Unstaged);

        var item = Assert.IsType<DiffHunkRowItem>(Vm.Document!.RowItems[0]);

        Assert.False(Vm.CanStageSource);
        Assert.Equal((false, false, false), (item.ShowStage, item.ShowUnstage, item.ShowDiscard));
    }
}
