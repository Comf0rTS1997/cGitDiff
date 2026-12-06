using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Repo;
using cGitDiff.RepoSettings;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsBranchesViewModelTests : IDisposable
{
    private readonly RepoSettingsTestKit kit = new();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RepoSettingsBranchesViewModel viewModel;

    public RepoSettingsBranchesViewModelTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.Git("push", "origin", "main:release");
        repo.Branch("feature");
        viewModel = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
    }

    public void Dispose()
    {
        kit.Dispose();
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Load_lists_every_local_branch_with_none_and_the_remote_branches_as_choices()
    {
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal(["feature", "main"], viewModel.Rows.Select(row => row.Name));
        RepoSettingsBranchRow main = viewModel.Rows.Single(row => row.Name == "main");
        Assert.Equal("origin/main", main.SelectedUpstream);
        Assert.True(main.IsCurrent);
        Assert.Equal([RepoSettingsBranchRow.NoUpstreamChoice, "origin/main", "origin/release"], main.Choices);
        Assert.Equal(RepoSettingsBranchRow.NoUpstreamChoice, viewModel.Rows.Single(row => row.Name == "feature").SelectedUpstream);
    }

    [Fact]
    public async Task Choosing_a_remote_branch_sets_the_upstream_and_shows_it_after_the_reload()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);

        viewModel.Rows.Single(row => row.Name == "feature").SelectedUpstream = "origin/release";
        await ((IAsyncRelayCommand)viewModel.ApplyUpstreamCommand).ExecutionTask!;

        Assert.Equal("refs/heads/release", repo.Git("config", "branch.feature.merge"));
        Assert.Equal("origin/release", viewModel.Rows.Single(row => row.Name == "feature").SelectedUpstream);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("feature now tracks origin/release"));
    }

    [Fact]
    public async Task Choosing_none_removes_the_upstream()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);

        viewModel.Rows.Single(row => row.Name == "main").SelectedUpstream = RepoSettingsBranchRow.NoUpstreamChoice;
        await ((IAsyncRelayCommand)viewModel.ApplyUpstreamCommand).ExecutionTask!;

        Assert.Equal(string.Empty, repo.TryGit("config", "branch.main.merge").StdoutText.Trim());
        Assert.Equal(RepoSettingsBranchRow.NoUpstreamChoice, viewModel.Rows.Single(row => row.Name == "main").SelectedUpstream);
    }

    [Fact]
    public async Task A_vanished_upstream_is_marked_gone_in_the_row()
    {
        repo.Git("branch", "--set-upstream-to=origin/release", "feature");
        origin.Git("branch", "-D", "release");
        repo.Git("fetch", "--prune", "origin");
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        RepoSettingsBranchRow feature = viewModel.Rows.Single(row => row.Name == "feature");
        Assert.True(feature.IsGone);
        Assert.Equal("origin/release (gone)", feature.SelectedUpstream);
        Assert.Equal("gone", feature.StatusText);
        Assert.Contains("origin/release (gone)", feature.Choices);
    }

    [Fact]
    public void The_none_entry_says_it_means_not_tracking_like_the_demo()
    {
        Assert.Equal("(none — not tracking)", RepoSettingsBranchRow.NoUpstreamChoice);
    }

    [Fact]
    public void Choosing_the_gone_entry_again_runs_nothing()
    {
        var command = new CountingCommand();
        var row = new RepoSettingsBranchRow("feature", false, "origin/x", true, 0, 0, [RepoSettingsBranchRow.NoUpstreamChoice, "origin/main"], command);

        row.SelectedUpstream = "origin/main";
        row.SelectedUpstream = "origin/x (gone)";

        Assert.Equal(1, command.Executions);
    }

    [Fact]
    public async Task Ahead_and_behind_are_shown_next_to_the_branch()
    {
        repo.CommitFile("b.txt", "two\n", "second");
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal("↑1 ↓0", viewModel.Rows.Single(row => row.Name == "main").StatusText);
    }

    [Fact]
    public async Task The_default_branch_box_lists_auto_then_the_local_branches_then_the_remote_ones_each_once()
    {
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal(["Auto (main)", "feature", "main", "origin/release"], viewModel.DefaultBranchOptions.Select(option => option.Label));
        Assert.Equal([null, "feature", "main", "origin/release"], viewModel.DefaultBranchOptions.Select(option => option.Value));
        Assert.True(viewModel.SelectedDefaultBranch!.IsAuto);
        Assert.Null(viewModel.DefaultBranchWarning);
        Assert.False(viewModel.HasDefaultBranchWarning);
    }

    [Fact]
    public async Task Choosing_a_branch_writes_the_setting_and_the_box_follows_after_the_refresh()
    {
        repo.Branch("develop");
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);

        viewModel.SelectedDefaultBranch = viewModel.DefaultBranchOptions.Single(option => option.Value == "develop");
        await viewModel.SetDefaultBranchCommand.ExecutionTask!;

        Assert.Equal("develop", repo.Git("config", "--local", "cgitdiff.defaultBranch"));
        Assert.Equal("develop", viewModel.SelectedDefaultBranch!.Value);
        Assert.Contains(RepoChangeFlags.All, kit.Workspace.Refreshes);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("develop is the default branch now"));
        Assert.Equal("Auto (develop)", viewModel.DefaultBranchOptions[0].Label);
    }

    [Fact]
    public async Task The_auto_entry_names_the_branch_auto_picks_whatever_the_setting_says()
    {
        repo.Branch("develop");
        repo.Git("config", "--local", "cgitdiff.defaultBranch", "feature");
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal("Auto (develop)", viewModel.DefaultBranchOptions[0].Label);
        Assert.Equal("feature", viewModel.SelectedDefaultBranch!.Value);
        Assert.Null(viewModel.DefaultBranchWarning);
    }

    [Fact]
    public async Task Choosing_auto_unsets_the_setting()
    {
        repo.Git("config", "--local", "cgitdiff.defaultBranch", "feature");
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);
        Assert.Equal("feature", viewModel.SelectedDefaultBranch!.Value);

        viewModel.SelectedDefaultBranch = viewModel.DefaultBranchOptions[0];
        await viewModel.SetDefaultBranchCommand.ExecutionTask!;

        Assert.Equal(string.Empty, repo.TryGit("config", "--local", "cgitdiff.defaultBranch").StdoutText.Trim());
        Assert.True(viewModel.SelectedDefaultBranch!.IsAuto);
        Assert.Contains(RepoChangeFlags.All, kit.Workspace.Refreshes);
    }

    [Fact]
    public async Task A_configured_branch_that_is_gone_shows_its_stale_text_and_stays_the_selection()
    {
        repo.Git("config", "--local", "cgitdiff.defaultBranch", "retired");
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal("retired", viewModel.SelectedDefaultBranch!.Value);
        Assert.Equal("retired (configured branch not found; using main)", viewModel.DefaultBranchWarning);
        Assert.True(viewModel.HasDefaultBranchWarning);
        Assert.Single(viewModel.DefaultBranchOptions, option => option.Value == "retired");
        Assert.Equal("Auto (main)", viewModel.DefaultBranchOptions[0].Label);
    }

    [Fact]
    public async Task A_configured_remote_branch_with_a_local_twin_is_kept_as_its_own_entry()
    {
        repo.Git("config", "--local", "cgitdiff.defaultBranch", "origin/main");
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal("origin/main", viewModel.SelectedDefaultBranch!.Value);
        Assert.Null(viewModel.DefaultBranchWarning);
        Assert.Single(viewModel.DefaultBranchOptions, option => option.Value == "origin/main");
    }

    [Fact]
    public async Task A_short_name_that_only_exists_on_the_remote_selects_that_remote_entry()
    {
        repo.Git("config", "--local", "cgitdiff.defaultBranch", "release");
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal("origin/release", viewModel.SelectedDefaultBranch!.Value);
        Assert.Null(viewModel.DefaultBranchWarning);
    }

    [Fact]
    public async Task Loading_the_box_does_not_write_the_setting()
    {
        repo.Git("config", "--local", "cgitdiff.defaultBranch", "feature");
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal("feature", repo.Git("config", "--local", "cgitdiff.defaultBranch"));
        Assert.Empty(kit.Workspace.Refreshes);
    }
}
