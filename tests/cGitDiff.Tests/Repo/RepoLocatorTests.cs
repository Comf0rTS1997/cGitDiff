using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoLocatorTests : IDisposable
{
    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly TempRepo repo = TempRepo.Init();

    public RepoLocatorTests()
    {
        repo.CommitFile("src/a.txt", "one\n", "first");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_main_worktree_reports_its_root_git_dir_and_name()
    {
        RepoContext opened = await context.OpenAsync(repo.Path);

        AssertSamePath(repo.Path, opened.WorktreeRoot);
        AssertSamePath(Path.Combine(repo.Path, ".git"), opened.GitDir);
        AssertSamePath(opened.GitDir, opened.CommonDir);
        Assert.True(opened.IsMainWorktree);
        Assert.Equal("repo", opened.DisplayName);
    }

    [Fact]
    public async Task Opening_a_sub_folder_finds_the_worktree_root()
    {
        RepoContext opened = await context.OpenAsync(Path.Combine(repo.Path, "src"));

        AssertSamePath(repo.Path, opened.WorktreeRoot);
    }

    [Fact]
    public async Task A_linked_worktree_has_its_own_git_dir_and_the_shared_common_dir()
    {
        repo.AddWorktree("linked-wt", "side", true);
        string linked = repo.WorktreePath("linked-wt");

        RepoContext main = await context.OpenAsync(repo.Path);
        RepoContext opened = await context.OpenAsync(linked);

        Assert.False(opened.IsMainWorktree);
        Assert.Equal("linked-wt", opened.DisplayName);
        AssertSamePath(linked, opened.WorktreeRoot);
        AssertSamePath(main.CommonDir, opened.CommonDir);
        Assert.Contains("worktrees", opened.GitDir, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(main, opened);
    }

    [Fact]
    public async Task Both_worktrees_of_a_repository_share_one_git_client()
    {
        repo.AddWorktree("linked-wt", "side", true);
        RepoContext main = await context.OpenAsync(repo.Path);
        RepoContext linked = await context.OpenAsync(repo.WorktreePath("linked-wt"));

        Assert.Same(context.Clients.For(main), context.Clients.For(linked));
    }

    [Fact]
    public async Task A_folder_that_is_not_a_repository_gives_a_plain_message()
    {
        string folder = TempDirectory.Create("plain");

        try
        {
            GitError error = await Assert.ThrowsAsync<GitError>(() => context.OpenAsync(folder));

            Assert.StartsWith("This folder is not a Git repository", error.Message);
            Assert.Contains(folder, error.Message);
        }
        finally
        {
            TempDirectory.Delete(folder);
        }
    }

    [Fact]
    public async Task A_missing_folder_gives_a_plain_message()
    {
        string missing = Path.Combine(repo.Root, "nowhere");

        GitError error = await Assert.ThrowsAsync<GitError>(() => context.OpenAsync(missing));

        Assert.StartsWith("The folder does not exist", error.Message);
    }

    [Fact]
    public async Task Contexts_for_the_same_worktree_are_equal_regardless_of_path_case()
    {
        RepoContext first = await context.OpenAsync(repo.Path);
        RepoContext second = first with { WorktreeRoot = first.WorktreeRoot.ToUpperInvariant(), GitDir = first.GitDir.ToUpperInvariant() };

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    private static void AssertSamePath(string expected, string actual)
    {
        Assert.Equal(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(expected)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(actual)),
            ignoreCase: true);
    }
}
