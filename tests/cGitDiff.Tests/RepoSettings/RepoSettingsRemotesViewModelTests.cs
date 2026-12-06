using cGitDiff.Core.Repo;
using cGitDiff.RepoSettings;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsRemotesViewModelTests : IDisposable
{
    private readonly RepoSettingsTestKit kit = new();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RepoSettingsRemotesViewModel viewModel;

    public RepoSettingsRemotesViewModelTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.Git("fetch", "origin");
        viewModel = new RepoSettingsRemotesViewModel(kit.Remotes, kit.RemoteActions, kit.Gate);
    }

    public void Dispose()
    {
        kit.Dispose();
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Load_shows_each_remote_with_its_url_and_branch_count()
    {
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        RepoSettingsRemoteRow row = Assert.Single(viewModel.Rows);
        Assert.Equal("origin", row.Name);
        Assert.Equal("1 branch", row.BranchesText);
        Assert.False(viewModel.IsEmpty);
    }

    [Fact]
    public async Task A_repository_without_remotes_says_so()
    {
        using TempRepo lonely = TempRepo.Init();
        lonely.CommitFile("a.txt", "x\n", "x");
        RepoContext context = await kit.OpenAsync(lonely);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.True(viewModel.IsEmpty);
    }

    [Fact]
    public async Task Add_runs_the_dialog_adds_the_remote_and_lists_it()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);
        kit.Dialogs.FillCustom = content =>
        {
            var dialog = Assert.IsType<RepoSettingsRemoteDialogViewModel>(content);
            Assert.False(dialog.CanConfirm);
            dialog.Name = "backup";
            dialog.Url = "https://example.com/backup.git";
            Assert.True(dialog.CanConfirm);
        };

        await viewModel.AddCommand.ExecuteAsync(null);

        Assert.Equal("https://example.com/backup.git", repo.Git("config", "remote.backup.url"));
        Assert.Equal(["backup", "origin"], viewModel.Rows.Select(row => row.Name));
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("Added the remote backup"));
    }

    [Fact]
    public async Task A_declined_add_dialog_changes_nothing()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);
        kit.Dialogs.CustomResult = false;

        await viewModel.AddCommand.ExecuteAsync(null);

        Assert.Single(viewModel.Rows);
        Assert.Empty(kit.Toasts.Toasts);
    }

    [Fact]
    public async Task Edit_url_asks_for_the_new_url_and_saves_it()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);
        kit.Dialogs.PromptAnswer = "https://example.com/moved.git";

        await viewModel.EditUrlCommand.ExecuteAsync(viewModel.Rows[0]);

        Assert.Equal("https://example.com/moved.git", repo.Git("config", "remote.origin.url"));
        Assert.Equal("https://example.com/moved.git", viewModel.Rows[0].Url);
        Assert.Equal("Enter the URL or folder of the remote.", kit.Dialogs.LastPromptValidate!(" "));
    }

    [Fact]
    public async Task Rename_refuses_a_name_that_is_taken_and_moves_the_tracking_branches_otherwise()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);
        kit.Dialogs.PromptAnswer = "upstream";

        await viewModel.RenameCommand.ExecuteAsync(viewModel.Rows[0]);

        Assert.Equal("upstream", repo.Git("config", "branch.main.remote"));
        Assert.Equal(["upstream"], viewModel.Rows.Select(row => row.Name));
        Assert.Equal("Enter a different name.", kit.Dialogs.LastPromptValidate!("origin"));
        Assert.NotNull(kit.Dialogs.LastPromptValidate!("a b"));
    }

    [Fact]
    public async Task Prune_lists_the_stale_branches_in_a_danger_dialog_before_it_deletes_them()
    {
        repo.Git("push", "origin", "main:gone");
        repo.Git("fetch", "origin");
        origin.Git("branch", "-D", "gone");
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);
        kit.Dialogs.DangerResult = false;

        await viewModel.PruneCommand.ExecuteAsync(viewModel.Rows[0]);

        Assert.Equal(["origin/gone"], kit.Dialogs.Dangers.Single().Items);
        Assert.Contains("origin/gone", repo.Git("branch", "--remotes"));

        kit.Dialogs.DangerResult = true;
        await viewModel.PruneCommand.ExecuteAsync(viewModel.Rows[0]);

        Assert.DoesNotContain("origin/gone", repo.Git("branch", "--remotes"));
    }

    [Fact]
    public async Task Prune_with_nothing_stale_only_says_so()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);

        await viewModel.PruneCommand.ExecuteAsync(viewModel.Rows[0]);

        Assert.Empty(kit.Dialogs.Dangers);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("Nothing to prune"));
    }

    [Fact]
    public async Task Remove_names_the_branches_that_stop_tracking_and_removes_only_after_the_confirmation()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);
        kit.Dialogs.DangerResult = false;

        await viewModel.RemoveCommand.ExecuteAsync(viewModel.Rows[0]);

        Assert.Equal(["main"], kit.Dialogs.Dangers.Single().Items);
        Assert.Single(viewModel.Rows);

        kit.Dialogs.DangerResult = true;
        await viewModel.RemoveCommand.ExecuteAsync(viewModel.Rows[0]);

        Assert.True(viewModel.IsEmpty);
        Assert.Equal(string.Empty, repo.TryGit("config", "branch.main.remote").StdoutText.Trim());
    }

    [Fact]
    public async Task The_palette_add_reads_the_names_first_so_a_taken_name_is_refused()
    {
        await kit.OpenAsync(repo);
        string? problem = null;
        kit.Dialogs.FillCustom = content =>
        {
            var dialog = Assert.IsType<RepoSettingsRemoteDialogViewModel>(content);
            dialog.Name = "origin";
            problem = dialog.NameError;
            dialog.Name = "mirror";
            dialog.Url = "https://example.com/mirror.git";
        };

        await kit.RemoteActions.AddPromptedAsync();

        Assert.Contains("already exists", problem);
        Assert.Equal("https://example.com/mirror.git", repo.Git("config", "remote.mirror.url"));
    }

    [Theory]
    [InlineData("origin", false)]
    [InlineData("my remote", false)]
    [InlineData("-x", false)]
    [InlineData("a..b", false)]
    [InlineData("team/fork", true)]
    [InlineData("backup", true)]
    public void Name_rules_accept_only_names_git_can_use(string name, bool valid)
    {
        string? problem = RepoSettingsRemoteRules.ValidateName(name, ["origin"]);

        Assert.Equal(valid, problem is null);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("-evil", false)]
    [InlineData("https://example.com/x.git", true)]
    [InlineData(@"C:\work\repo", true)]
    public void Url_rules_refuse_empty_and_option_like_urls(string url, bool valid)
    {
        Assert.Equal(valid, RepoSettingsRemoteRules.ValidateUrl(url) is null);
    }
}
