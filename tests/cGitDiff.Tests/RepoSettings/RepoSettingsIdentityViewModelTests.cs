using cGitDiff.Core.Repo;
using cGitDiff.RepoSettings;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsIdentityViewModelTests : IDisposable
{
    private readonly RepoSettingsTestKit kit = new();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RepoSettingsIdentityViewModel viewModel;

    public RepoSettingsIdentityViewModelTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        viewModel = new RepoSettingsIdentityViewModel(kit.Config, kit.Runner, kit.Toasts, kit.Gate);
    }

    public void Dispose()
    {
        kit.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Without_a_local_identity_the_fields_are_empty_and_the_summary_names_the_global_one()
    {
        RepoContext context = await kit.OpenAsync(repo);

        await viewModel.LoadAsync(context, CancellationToken.None);

        Assert.Equal(string.Empty, viewModel.Name);
        Assert.Equal(string.Empty, viewModel.Email);
        Assert.False(viewModel.HasLocalOverride);
        Assert.Equal(" Now using your global identity.", viewModel.GlobalNote);
        Assert.Equal("Test User", viewModel.NamePlaceholder);
        Assert.Equal("test@example.com", viewModel.EmailPlaceholder);
        Assert.False(viewModel.SaveCommand.CanExecute(null));
        Assert.False(viewModel.UseGlobalCommand.CanExecute(null));
    }

    [Fact]
    public async Task Typing_enables_save_and_save_writes_the_local_config()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);

        viewModel.Name = "Local Person";
        viewModel.Email = "local@example.com";
        Assert.True(viewModel.SaveCommand.CanExecute(null));
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Local Person", repo.Git("config", "--local", "user.name"));
        Assert.Equal("local@example.com", repo.Git("config", "--local", "user.email"));
        Assert.True(viewModel.HasLocalOverride);
        Assert.Equal(string.Empty, viewModel.GlobalNote);
        Assert.Equal("Local Person", viewModel.NamePlaceholder);
        Assert.False(viewModel.SaveCommand.CanExecute(null));
        Assert.True(viewModel.UseGlobalCommand.CanExecute(null));
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("Saved the identity"));
    }

    [Fact]
    public async Task Use_global_removes_both_overrides_and_clears_the_fields()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await kit.Config.SetIdentityAsync(context, "Local Person", "local@example.com", CancellationToken.None);
        await viewModel.LoadAsync(context, CancellationToken.None);
        Assert.Equal("Local Person", viewModel.Name);

        await viewModel.UseGlobalCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, viewModel.Name);
        Assert.Equal(string.Empty, viewModel.Email);
        Assert.False(viewModel.UseGlobalCommand.CanExecute(null));
        Assert.Equal(string.Empty, repo.TryGit("config", "--local", "user.name").StdoutText.Trim());
    }

    [Fact]
    public async Task A_name_that_looks_like_an_option_is_refused_before_git_sees_it()
    {
        RepoContext context = await kit.OpenAsync(repo);
        await viewModel.LoadAsync(context, CancellationToken.None);

        viewModel.Name = "--global";

        Assert.NotNull(viewModel.NameError);
        Assert.False(viewModel.SaveCommand.CanExecute(null));
    }
}
