using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Welcome;

namespace cGitDiff.Tests.Welcome;

public sealed class WelcomeViewModelTests : IDisposable
{
    private readonly ShellTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    private WelcomeViewModel Make()
    {
        var commands = new ShellRepositoryCommands(host.Workspace, host.Windows, host.Files, host.Dialogs, null!, host.GitClient, null!, host.Toasts);
        return new WelcomeViewModel(host.Settings.Store, commands, host.Windows, host.Workspace, host.Time, new WelcomeWorktreeCounter(host.GitClient));
    }

    [Fact]
    public void TheRecentList_ShowsNamePathAndAge_NewestFirst()
    {
        host.Settings.Store.Update<ShellSettings>(settings => settings
            .WithRecent(@"C:\work\older", host.Time.Now.AddDays(-3))
            .WithRecent(@"C:\work\newer\", host.Time.Now.AddHours(-2)));

        var recent = Make().Recent;

        Assert.Equal(["newer", "older"], recent.Select(item => item.Name));
        Assert.Equal([@"C:\work\newer\", @"C:\work\older"], recent.Select(item => item.Path));
        Assert.Equal(["2 hours ago", "3 days ago"], recent.Select(item => item.Age));
    }

    [Fact]
    public void WithoutHistory_TheRecentSectionIsHidden()
    {
        Assert.False(Make().HasRecent);
    }

    [Fact]
    public async Task ClickingARecentRepository_SwitchesThisWindowToIt()
    {
        host.Settings.Store.Update<ShellSettings>(settings => settings.WithRecent(@"C:\work\app", host.Time.Now));
        var viewModel = Make();

        await viewModel.OpenRecentCommand.ExecuteAsync(viewModel.Recent[0]);

        Assert.Equal([@"C:\work\app"], host.Windows.FocusedPaths);
    }

    [Fact]
    public void TheThreeWaysToGetARepository_AreCommands()
    {
        var viewModel = Make();

        Assert.NotNull(viewModel.OpenRepositoryCommand);
        Assert.NotNull(viewModel.CloneCommand);
        Assert.NotNull(viewModel.InitCommand);
    }
}
