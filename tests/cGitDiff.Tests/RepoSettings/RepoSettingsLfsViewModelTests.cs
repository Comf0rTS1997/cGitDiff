using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Lfs;
using cGitDiff.RepoSettings;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Lfs;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsLfsViewModelTests : IDisposable
{
    private static readonly RepoContext Repo = FakeWorkspace.MakeRepo("lfssettings");

    private readonly RepoSettingsTestKit kit = new();
    private readonly FakeLfsService lfs = new();
    private readonly RepoSettingsLfsViewModel viewModel;

    public RepoSettingsLfsViewModelTests()
    {
        kit.Workspace.Focus(Repo);
        viewModel = new RepoSettingsLfsViewModel(lfs, new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts), kit.Gate);
    }

    public void Dispose()
    {
        kit.Dispose();
    }

    [Fact]
    public async Task Load_shows_the_version_hooks_patterns_and_locks()
    {
        lfs.Status = new LfsStatus(true, "3.7.1", true, ["pre-push"], null);
        lfs.Patterns.Add(new LfsPattern("*.psd", ".gitattributes", true));
        lfs.Locks.Add(new LfsLock("1", "b.psd", "Alice", false, null));
        lfs.Locks.Add(new LfsLock("2", "a.psd", "me", true, null));

        await viewModel.LoadAsync(Repo, CancellationToken.None);

        Assert.True(viewModel.IsAvailable);
        Assert.StartsWith("Git LFS 3.7.1 · missing hooks: pre-push.", viewModel.IntroText);
        Assert.EndsWith("Diffs, blame and image compare show the real content.", viewModel.IntroText);
        Assert.Equal("*.psd", Assert.Single(viewModel.Patterns).Pattern);
        Assert.Equal(["a.psd", "b.psd"], viewModel.Locks.Select(row => row.Path));
        Assert.Equal(["Unlock", "Force unlock…"], viewModel.Locks.Select(row => row.ActionText));
        Assert.False(viewModel.HasNoLocks);
        Assert.False(viewModel.IsLoadingLocks);
    }

    [Fact]
    public async Task With_everything_installed_the_intro_is_one_paragraph_that_says_hooks_installed()
    {
        await viewModel.LoadAsync(Repo, CancellationToken.None);

        Assert.StartsWith("Git LFS 3.7.1 · hooks installed. Files matching these patterns live on the LFS server;", viewModel.IntroText);
    }

    [Fact]
    public async Task A_missing_filter_is_named_in_the_intro()
    {
        lfs.Status = new LfsStatus(true, "3.7.1", false, [], null);

        await viewModel.LoadAsync(Repo, CancellationToken.None);

        Assert.Contains("the clean and smudge filter is not set up", viewModel.IntroText);
    }

    [Fact]
    public async Task Lock_rows_say_who_holds_the_lock_and_how_long_ago()
    {
        lfs.Locks.Add(new LfsLock("1", "a.psd", "me", true, DateTimeOffset.Now.AddHours(-3)));
        lfs.Locks.Add(new LfsLock("2", "b.psd", "Alice", false, null));

        await viewModel.LoadAsync(Repo, CancellationToken.None);

        Assert.Equal("You · 3 h ago", viewModel.Locks[0].DetailText);
        Assert.Equal("Alice", viewModel.Locks[1].DetailText);
    }

    [Fact]
    public async Task When_git_lfs_is_missing_the_problem_is_shown_and_nothing_else_is_asked()
    {
        lfs.Status = LfsStatus.Unavailable("git: 'lfs' is not a git command.");

        await viewModel.LoadAsync(Repo, CancellationToken.None);

        Assert.False(viewModel.IsAvailable);
        Assert.Equal("git: 'lfs' is not a git command.", viewModel.Problem);
        Assert.Empty(viewModel.Patterns);
        Assert.DoesNotContain("locks", lfs.Calls);
    }

    [Fact]
    public async Task A_lock_server_error_is_shown_next_to_the_empty_list()
    {
        lfs.LocksError = "server unreachable";

        await viewModel.LoadAsync(Repo, CancellationToken.None);

        Assert.Equal("server unreachable", viewModel.LocksError);
        Assert.True(viewModel.HasLocksError);
        Assert.True(viewModel.HasNoLocks);
    }

    [Fact]
    public async Task Track_pattern_prompts_tracks_and_lists_the_new_pattern()
    {
        await viewModel.LoadAsync(Repo, CancellationToken.None);
        kit.Dialogs.PromptAnswer = "*.zip";

        await viewModel.TrackPatternCommand.ExecuteAsync(null);

        Assert.Equal(["track *.zip"], lfs.Calls.Where(call => call.StartsWith("track")));
        Assert.Equal("*.zip", Assert.Single(viewModel.Patterns).Pattern);
        Assert.False(viewModel.HasNoPatterns);
    }

    [Fact]
    public async Task Untrack_removes_the_pattern_from_its_attributes_file()
    {
        var pattern = new LfsPattern("*.psd", "art/.gitattributes", false);
        lfs.Patterns.Add(pattern);
        await viewModel.LoadAsync(Repo, CancellationToken.None);

        await viewModel.UntrackCommand.ExecuteAsync(pattern);

        Assert.Contains("untrack *.psd in art/.gitattributes", lfs.Calls);
        Assert.True(viewModel.HasNoPatterns);
    }

    [Fact]
    public async Task Unlock_on_my_lock_is_direct_and_on_somebody_elses_goes_through_the_danger_dialog()
    {
        lfs.Locks.Add(new LfsLock("1", "a.psd", "me", true, null));
        lfs.Locks.Add(new LfsLock("2", "b.psd", "Alice", false, null));
        await viewModel.LoadAsync(Repo, CancellationToken.None);

        await viewModel.ReleaseCommand.ExecuteAsync(viewModel.Locks[0]);
        Assert.Empty(kit.Dialogs.Dangers);
        await viewModel.ReleaseCommand.ExecuteAsync(viewModel.Locks[0]);

        Assert.Equal(["unlock a.psd", "force-unlock b.psd"], lfs.Calls.Where(call => call.Contains("unlock")));
        Assert.Single(kit.Dialogs.Dangers);
        Assert.Empty(viewModel.Locks);
    }

    [Fact]
    public async Task Refresh_locks_asks_the_server_again()
    {
        await viewModel.LoadAsync(Repo, CancellationToken.None);
        lfs.Locks.Add(new LfsLock("1", "late.psd", "Alice", false, null));

        await viewModel.RefreshLocksCommand.ExecuteAsync(null);

        Assert.Equal(["late.psd"], viewModel.Locks.Select(row => row.Path));
    }
}
