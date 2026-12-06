using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>Proves the runner's stash-run-restore retry against real git through the Core autostash helper.</summary>
public sealed class OperationAutostashIntegrationTests : IDisposable
{
    private const string LocalChangesStderr = "error: Your local changes to the following files would be overwritten by checkout:\n\ta.txt\nPlease commit your changes or stash them before you switch branches.\nAborting";
    private const string TrackedFile = "a.txt";
    private const string UntrackedFile = "scratch.txt";

    private readonly GitTestContext git = GitTestContext.Shared;
    private readonly TempRepo repo = TempRepo.Init();
    private readonly FakeWorkspace workspace = new();
    private readonly FakeDialogService dialogs = new();
    private readonly FakeToastService toasts = new();
    private readonly ServiceProvider services;
    private readonly OperationRunner runner;

    public OperationAutostashIntegrationTests()
    {
        services = new ServiceCollection()
            .AddGitServices()
            .AddRepoServices()
            .AddMergeServices()
            .AddStashServices()
            .AddSingleton(git.GitEnv)
            .AddSingleton<IOperationAutostash, OperationAutostash>()
            .BuildServiceProvider();
        runner = new OperationRunner(workspace, dialogs, toasts, services.GetRequiredService<IOperationAutostash>(), new FakeUiDispatcher());
    }

    public void Dispose()
    {
        services.Dispose();
        repo.Dispose();
    }

    [Fact]
    public void The_real_adapter_is_available()
    {
        Assert.True(services.GetRequiredService<IOperationAutostash>().IsAvailable);
    }

    [Fact]
    public async Task A_local_changes_refusal_is_retried_on_a_clean_tree_and_the_changes_come_back()
    {
        repo.CommitFile(TrackedFile, "committed\n", "first");
        repo.Write(TrackedFile, "edited\n");
        repo.Write(UntrackedFile, "untracked\n");
        workspace.Focus(await git.OpenAsync(repo.Path));
        var calls = 0;
        var cleanDuringRetry = false;
        var request = new OperationRequest<string>(
            "Checkout",
            async (_, _) =>
            {
                calls++;

                if (calls == 1)
                {
                    throw new GitError(["checkout", "other"], 1, LocalChangesStderr);
                }

                cleanDuringRetry = repo.Git("status", "--porcelain").Length == 0;
                return "done";
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, calls);
        Assert.True(cleanDuringRetry, "The retry ran while the tree was still dirty, so nothing was stashed.");
        Assert.Equal("Stash, run, restore", Assert.Single(dialogs.Confirms).ConfirmText);
        Assert.Equal("edited\n", File.ReadAllText(Path.Combine(repo.Path, TrackedFile)));
        Assert.Equal("untracked\n", File.ReadAllText(Path.Combine(repo.Path, UntrackedFile)));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task An_operation_that_stops_in_a_conflict_keeps_the_stash_and_reaches_the_caller_as_stopped()
    {
        repo.CommitFile(TrackedFile, "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile(TrackedFile, "side\n", "side change");
        repo.Checkout("main");
        repo.CommitFile(TrackedFile, "main\n", "main change");
        repo.Write(UntrackedFile, "untracked\n");
        workspace.Focus(await git.OpenAsync(repo.Path));
        var calls = 0;
        var request = new OperationRequest<MergeOperationOutcome>(
            "Merge",
            (_, _) =>
            {
                calls++;

                if (calls == 1)
                {
                    return Task.FromException<MergeOperationOutcome>(new GitError(["merge", "side"], 1, LocalChangesStderr));
                }

                repo.TryGit("merge", "--no-edit", "side");
                return Task.FromResult(MergeOperationOutcome.Stopped);
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(MergeOperationOutcome.Stopped, result.Value);
        Assert.Empty(dialogs.Errors);
        Assert.Contains("cGitDiff autostash", repo.Git("stash", "list"));
        Assert.Contains(toasts.Toasts, toast => toast.Text.Contains("kept in the stash list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Declining_the_prompt_leaves_the_tree_untouched()
    {
        repo.CommitFile(TrackedFile, "committed\n", "first");
        repo.Write(TrackedFile, "edited\n");
        workspace.Focus(await git.OpenAsync(repo.Path));
        dialogs.ConfirmResult = false;
        var request = new OperationRequest<string>(
            "Checkout",
            (_, _) => Task.FromException<string>(new GitError(["checkout", "other"], 1, LocalChangesStderr)),
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);

        Assert.Equal(OperationStatus.Cancelled, result.Status);
        Assert.Equal("edited\n", File.ReadAllText(Path.Combine(repo.Path, TrackedFile)));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }
}
