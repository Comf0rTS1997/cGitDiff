using cGitDiff.Core.Repo;
using cGitDiff.RepoSettings;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsUpstreamActionsTests : IDisposable
{
    private readonly RepoSettingsTestKit kit = new();
    private readonly ScriptedDialogs dialogs = new();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RepoSettingsUpstreamActions actions;

    public RepoSettingsUpstreamActionsTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.Git("push", "origin", "main:feature");
        repo.Git("fetch", "origin");
        repo.Branch("feature");
        actions = new RepoSettingsUpstreamActions(kit.Workspace, kit.Refs, kit.Branches, kit.Runner, dialogs, kit.Toasts);
    }

    public void Dispose()
    {
        kit.Dispose();
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Set_asks_for_the_branch_then_the_remote_branch_and_runs_set_upstream_to()
    {
        await kit.OpenAsync(repo);
        dialogs.PromptAnswers.Enqueue("feature");
        dialogs.PromptAnswers.Enqueue(" origin/feature ");

        await actions.SetPromptedAsync();

        Assert.Equal("refs/heads/feature", repo.Git("config", "branch.feature.merge"));
        Assert.Equal("origin", repo.Git("config", "branch.feature.remote"));
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "feature now tracks origin/feature.");
    }

    [Fact]
    public async Task Set_starts_on_the_current_branch_and_suggests_the_remote_branch_of_the_same_name()
    {
        await kit.OpenAsync(repo);
        dialogs.PromptAnswers.Enqueue("feature");
        dialogs.PromptAnswers.Enqueue(null);

        await actions.SetPromptedAsync();

        Assert.Equal("main", dialogs.Prompts[0].InitialText);
        Assert.Equal("origin/feature", dialogs.Prompts[1].InitialText);
        Assert.Equal(string.Empty, repo.TryGit("config", "branch.feature.merge").StdoutText.Trim());
    }

    [Fact]
    public async Task Set_refuses_names_that_are_not_branches_before_git_sees_them()
    {
        await kit.OpenAsync(repo);
        dialogs.PromptAnswers.Enqueue("main");
        dialogs.PromptAnswers.Enqueue(null);

        await actions.SetPromptedAsync();

        Assert.Null(dialogs.Prompts[0].Validate("main"));
        Assert.Contains("not a local branch", dialogs.Prompts[0].Validate("nope"));
        Assert.Equal("Enter a local branch.", dialogs.Prompts[0].Validate(" "));
        Assert.Null(dialogs.Prompts[1].Validate("origin/main"));
        Assert.Contains("not a remote branch", dialogs.Prompts[1].Validate("origin/zzz"));
        Assert.Contains("not a remote branch", dialogs.Prompts[1].Validate("--delete"));
    }

    [Fact]
    public async Task A_cancelled_first_prompt_changes_nothing_and_asks_no_second_question()
    {
        await kit.OpenAsync(repo);

        await actions.SetPromptedAsync();

        Assert.Single(dialogs.Prompts);
        Assert.Empty(kit.Toasts.Toasts);
    }

    [Fact]
    public async Task Set_without_remote_branches_tells_the_user_to_fetch_and_asks_nothing()
    {
        using TempRepo lonely = TempRepo.Init();
        lonely.CommitFile("a.txt", "x\n", "x");
        await kit.OpenAsync(lonely);

        await actions.SetPromptedAsync();

        Assert.Empty(dialogs.Prompts);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("Fetch first"));
    }

    [Fact]
    public async Task Unset_offers_only_branches_that_have_an_upstream_and_removes_it()
    {
        await kit.OpenAsync(repo);
        dialogs.PromptAnswers.Enqueue("main");

        await actions.UnsetPromptedAsync();

        Assert.Equal("main", dialogs.Prompts[0].InitialText);
        Assert.Null(dialogs.Prompts[0].Validate("main"));
        Assert.Contains("not a branch with an upstream", dialogs.Prompts[0].Validate("feature"));
        Assert.Equal(string.Empty, repo.TryGit("config", "branch.main.merge").StdoutText.Trim());
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "main has no upstream now.");
    }

    [Fact]
    public async Task Unset_when_no_branch_has_an_upstream_only_says_so()
    {
        repo.Git("branch", "--unset-upstream", "main");
        await kit.OpenAsync(repo);

        await actions.UnsetPromptedAsync();

        Assert.Empty(dialogs.Prompts);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "No local branch has an upstream.");
    }

    [Fact]
    public void Without_a_repository_the_actions_report_it_for_the_palette()
    {
        Assert.False(actions.HasRepository);

        kit.Workspace.Focus(cGitDiff.Tests.App.FakeWorkspace.MakeRepo("upstreamrepo"));

        Assert.True(actions.HasRepository);
    }
}
