using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Diff;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>Review-fix regression tests that need real repositories: a submodule on the dispatcher, and staging while whitespace is ignored.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffReviewFixGitTests : IDisposable
{
    private readonly WpfAppFixture wpf;
    private readonly TempRepo origin = TempRepo.Init();
    private readonly TempRepo repo = TempRepo.Init();

    public DiffReviewFixGitTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
        origin.Dispose();
        repo.Dispose();
    }

    private void AddSubmoduleWithANewCommit()
    {
        origin.CommitFile("x.txt", "1\n", "c1");
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Git("submodule", "add", origin.Path, "sub");
        repo.Commit("add submodule");
        repo.GitIn(System.IO.Path.Combine(repo.Path, "sub"), "commit", "--allow-empty", "-m", "c2");
    }

    private async Task LoadAndSettleAsync(DiffViewModelHarness harness, DiffLocation location)
    {
        await wpf.RunAsync(async () =>
        {
            harness.ViewModel.IsStagingMode = true;
            await harness.ViewModel.LoadAsync(location, CancellationToken.None);
            await Task.Delay(500);
        });
    }

    [Fact]
    public async Task Selecting_a_submodule_whose_checkout_moved_shows_its_pointer_diff_without_crashing()
    {
        AddSubmoduleWithANewCommit();
        using var harness = new DiffViewModelHarness(repo);

        await LoadAndSettleAsync(harness, new DiffLocation(harness.Repo, new DiffTarget.WorkingTreeVsIndex(), "sub", null));

        DiffViewModel vm = harness.ViewModel;
        Assert.True(vm.Source!.IsSubmodule);
        Assert.Equal(DiffViewState.Text, vm.State);
        Assert.Null(vm.ExpandError);
        Assert.False(vm.CanStageSource);
        Assert.Contains(vm.Source.Hunks.SelectMany(h => h.Lines), line => line.Text.StartsWith("Subproject commit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_submodule_bump_in_a_commit_shows_no_false_unchanged_lines_warning()
    {
        AddSubmoduleWithANewCommit();
        repo.Git("add", "sub");
        GitObjectId bump = repo.Commit("bump submodule");
        using var harness = new DiffViewModelHarness(repo);

        await LoadAndSettleAsync(harness, new DiffLocation(harness.Repo, new DiffTarget.CommitVsFirstParent(bump), "sub", null));

        Assert.Null(harness.ViewModel.ExpandError);
        Assert.DoesNotContain(harness.ViewModel.Banners, banner => banner.Contains("could not be read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_patch_from_a_diff_that_ignores_whitespace_does_not_apply_which_is_why_stage_is_off()
    {
        SetUpWhitespaceFile();
        using var harness = new DiffViewModelHarness(repo);
        DiffService service = DiffTestKit.CreateService();
        var target = new DiffTarget.WorkingTreeVsIndex();

        DiffFile ignoring = await service.GetFileDiffAsync(harness.Repo, target, "a.txt", new DiffOptions(3, DiffWhitespaceMode.IgnoreAll), CancellationToken.None);
        DiffFile showing = await service.GetFileDiffAsync(harness.Repo, target, "a.txt", DiffOptions.Standard, CancellationToken.None);

        Assert.NotEqual(0, DiffTestKit.Apply(repo, DiffPatchBuilder.BuildHunkPatch(ignoring, 0, false), "--cached", "--check").ExitCode);
        Assert.Equal(0, DiffTestKit.Apply(repo, DiffPatchBuilder.BuildHunkPatch(showing, 0, false), "--cached", "--check").ExitCode);
    }

    [Fact]
    public async Task The_view_stages_nothing_while_whitespace_is_ignored_and_stages_once_it_is_shown_again()
    {
        SetUpWhitespaceFile();
        using var harness = new DiffViewModelHarness(repo);
        var location = new DiffLocation(harness.Repo, new DiffTarget.WorkingTreeVsIndex(), "a.txt", null);
        harness.ViewModel.IsStagingMode = true;

        await wpf.RunAsync(async () =>
        {
            harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);
            await harness.ViewModel.LoadAsync(location, CancellationToken.None);
            harness.ViewModel.StageHunkCommand.Execute(0);
        });
        Assert.Empty(harness.Requests);

        await wpf.RunAsync(async () =>
        {
            harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.Show);
            await harness.ViewModel.LoadAsync(location, CancellationToken.None);
            harness.ViewModel.StageHunkCommand.Execute(0);
        });

        DiffStagingRequest request = Assert.Single(harness.Requests);
        Assert.Equal(0, DiffTestKit.Apply(repo, request.Patch, "--cached").ExitCode);
    }

    // Line 2 only changes in whitespace, so with whitespace ignored git prints it as context from the new side.
    private void SetUpWhitespaceFile()
    {
        repo.CommitFile("a.txt", DiffTestKit.Join("a", "  b", "c", "d", "e", "f", "g", "h"), "base");
        repo.Write("a.txt", DiffTestKit.Join("a", "    b", "c", "D", "e", "f", "g", "h"));
    }
}
