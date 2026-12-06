using cGitDiff.Core.Commit;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesCommitServiceTests : IDisposable
{
    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly CommitService service;
    private readonly TempRepo repo = TempRepo.Init();

    public ChangesCommitServiceTests()
    {
        service = new CommitService(context.Clients);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Commits_the_staged_changes_with_a_multi_line_message_from_stdin()
    {
        repo.Write("a.txt", "1\n");
        repo.Git("add", "a.txt");
        string message = "Add a\n\nThe description line one.\nLine two with \"quotes\" and 'apostrophes'.";

        CommitResult result = await service.CommitAsync(await OpenAsync(), Request(message), CancellationToken.None);

        Assert.Equal(repo.Head, result.Id);
        Assert.Equal("Add a", result.Summary);
        Assert.Equal(message, repo.Git("log", "-1", "--format=%B").TrimEnd());
    }

    [Fact]
    public async Task Commits_only_what_is_staged()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("a.txt", "2\n").Write("b.txt", "b\n");
        repo.Git("add", "b.txt");

        await service.CommitAsync(await OpenAsync(), Request("Add b"), CancellationToken.None);

        Assert.Equal("b.txt", repo.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain=v1"));
    }

    [Fact]
    public async Task Amend_replaces_the_last_commit_with_the_new_message()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        GitObjectId before = repo.Head;
        repo.Write("a.txt", "2\n");
        repo.Git("add", "a.txt");

        CommitResult result = await service.CommitAsync(await OpenAsync(), Request("First, better") with { Amend = true }, CancellationToken.None);

        Assert.NotEqual(before, result.Id);
        Assert.Equal("1", repo.Git("rev-list", "--count", "HEAD"));
        Assert.Equal("First, better", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Amend_with_nothing_staged_only_rewrites_the_message()
    {
        repo.CommitFile("a.txt", "1\n", "first");

        await service.CommitAsync(await OpenAsync(), Request("Reworded") with { Amend = true }, CancellationToken.None);

        Assert.Equal("Reworded", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task SignOff_adds_the_trailer()
    {
        repo.Write("a.txt", "1\n");
        repo.Git("add", "a.txt");

        await service.CommitAsync(await OpenAsync(), Request("Add a") with { SignOff = true }, CancellationToken.None);

        Assert.Contains("Signed-off-by: Test User <test@example.com>", repo.Git("log", "-1", "--format=%B"));
    }

    [Fact]
    public async Task Git_applies_commit_gpgsign_by_itself_and_the_service_adds_no_sign_flag()
    {
        repo.Git("config", "commit.gpgsign", "true");
        repo.Git("config", "gpg.program", "changes-no-such-gpg-program");
        repo.Write("a.txt", "1\n");
        repo.Git("add", "a.txt");
        RepoContext ctx = await OpenAsync();

        cGitDiff.Core.Git.GitError error = await Assert.ThrowsAsync<cGitDiff.Core.Git.GitError>(
            () => service.CommitAsync(ctx, Request("Needs a signature"), CancellationToken.None));

        Assert.Contains("changes-no-such-gpg-program", error.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("-S", LastCommitArguments());
        Assert.DoesNotContain(LastCommitArguments(), argument => argument.StartsWith("--gpg-sign", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Commits_unsigned_and_without_a_sign_flag_when_git_is_not_asked_to_sign()
    {
        repo.Write("a.txt", "1\n");
        repo.Git("add", "a.txt");

        await service.CommitAsync(await OpenAsync(), Request("Plain commit"), CancellationToken.None);

        Assert.DoesNotContain("-S", LastCommitArguments());
        Assert.Equal("N", repo.Git("log", "-1", "--format=%G?"));
    }

    [Fact]
    public async Task A_failing_hook_blocks_the_commit_unless_no_verify_is_set()
    {
        repo.Write(".git/hooks/pre-commit", "#!/bin/sh\necho \"hook says no\" >&2\nexit 1\n");
        repo.Write("a.txt", "1\n");
        repo.Git("add", "a.txt");
        RepoContext ctx = await OpenAsync();

        cGitDiff.Core.Git.GitError error = await Assert.ThrowsAsync<cGitDiff.Core.Git.GitError>(
            () => service.CommitAsync(ctx, Request("Add a"), CancellationToken.None));
        CommitResult result = await service.CommitAsync(ctx, Request("Add a") with { NoVerify = true }, CancellationToken.None);

        Assert.Contains("hook says no", error.Message);
        Assert.Equal(repo.Head, result.Id);
    }

    [Fact]
    public async Task Nothing_staged_gives_a_plain_message()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("a.txt", "2\n").Write("untracked.txt", "u\n");
        RepoContext ctx = await OpenAsync();

        cGitDiff.Core.Git.GitError error = await Assert.ThrowsAsync<cGitDiff.Core.Git.GitError>(
            () => service.CommitAsync(ctx, Request("Nothing"), CancellationToken.None));

        Assert.Equal("There is nothing to commit. Stage some changes first.", error.Message);
        Assert.Equal("1", repo.Git("rev-list", "--count", "HEAD"));
    }

    [Fact]
    public async Task An_empty_message_is_refused_by_git()
    {
        repo.Write("a.txt", "1\n");
        repo.Git("add", "a.txt");
        RepoContext ctx = await OpenAsync();

        await Assert.ThrowsAsync<cGitDiff.Core.Git.GitError>(() => service.CommitAsync(ctx, Request(string.Empty), CancellationToken.None));
    }

    [Fact]
    public async Task Returns_the_full_last_message_and_null_before_the_first_commit()
    {
        RepoContext ctx = await OpenAsync();
        Assert.Null(await service.GetLastCommitMessageAsync(ctx, CancellationToken.None));

        repo.CommitFile("a.txt", "1\n", "Summary line\n\nBody line one.\nBody line two.");

        Assert.Equal("Summary line\n\nBody line one.\nBody line two.", await service.GetLastCommitMessageAsync(ctx, CancellationToken.None));
    }

    [Fact]
    public async Task Reads_the_prepared_merge_message_without_comment_lines()
    {
        repo.CreateMergeConflict("c.txt", "side");

        string? message = await service.GetPendingMessageAsync(await OpenAsync(), CancellationToken.None);

        Assert.NotNull(message);
        Assert.StartsWith("Merge branch 'side'", message);
        Assert.DoesNotContain("#", message);
    }

    [Fact]
    public async Task Has_no_pending_message_outside_a_merge()
    {
        repo.CommitFile("a.txt", "1\n", "first");

        Assert.Null(await service.GetPendingMessageAsync(await OpenAsync(), CancellationToken.None));
    }

    private IReadOnlyList<string> LastCommitArguments()
    {
        return context.Log.Entries
            .Last(entry => entry.Args.Contains("commit") && entry.Args.Contains("-F") && string.Equals(Path.GetFullPath(entry.WorkingDirectory), Path.GetFullPath(repo.Path), StringComparison.OrdinalIgnoreCase))
            .Args;
    }

    private static CommitRequest Request(string message)
    {
        return new CommitRequest(message, false, false, false);
    }

    private Task<RepoContext> OpenAsync()
    {
        return context.OpenAsync(repo.Path);
    }
}
