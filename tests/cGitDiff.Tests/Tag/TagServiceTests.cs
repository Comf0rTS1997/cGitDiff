using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Tag;

public sealed class TagServiceTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public TagServiceTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
    }

    public void Dispose()
    {
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Create_lightweight_points_the_tag_at_the_commit()
    {
        GitObjectId first = repo.Head;
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Tags.CreateLightweightAsync(context, "v1", first.ToString(), CancellationToken.None);

        Assert.Equal("commit", repo.Git("cat-file", "-t", "refs/tags/v1"));
        Assert.Equal(first.ToString(), repo.Git("rev-parse", "v1"));
    }

    [Fact]
    public async Task Create_annotated_keeps_the_whole_message_including_lines_that_start_with_a_hash()
    {
        RepoContext context = await ops.OpenAsync(repo);
        const string message = "Release one\n\n# not a comment\nsecond paragraph";

        await ops.Tags.CreateAnnotatedAsync(context, "v1", "HEAD", message, CancellationToken.None);

        Assert.Equal("tag", repo.Git("cat-file", "-t", "refs/tags/v1"));
        Assert.Equal(message, repo.Git("tag", "--list", "v1", "--format=%(contents)").TrimEnd());
    }

    [Fact]
    public async Task Create_annotated_without_a_message_is_refused()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Tags.CreateAnnotatedAsync(context, "v1", "HEAD", "  ", CancellationToken.None));

        Assert.Equal(string.Empty, repo.Git("tag", "--list"));
    }

    [Fact]
    public async Task Create_refuses_a_tag_name_that_looks_like_an_option()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Tags.CreateLightweightAsync(context, "-d", "HEAD", CancellationToken.None));
    }

    [Fact]
    public async Task Delete_removes_the_tag()
    {
        repo.Tag("v1");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Tags.DeleteAsync(context, "v1", CancellationToken.None);

        Assert.Equal(string.Empty, repo.Git("tag", "--list"));
    }

    [Fact]
    public async Task Push_sends_the_tag_to_the_remote()
    {
        repo.Tag("v1");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Tags.PushAsync(context, "origin", "v1", null, CancellationToken.None);

        Assert.Equal("v1", origin.Git("tag", "--list"));
    }

    [Fact]
    public async Task Delete_remote_removes_the_tag_from_the_remote_only()
    {
        repo.Tag("v1");
        repo.Git("push", "origin", "refs/tags/v1");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Tags.DeleteRemoteAsync(context, "origin", "v1", CancellationToken.None);

        Assert.Equal(string.Empty, origin.Git("tag", "--list"));
        Assert.Equal("v1", repo.Git("tag", "--list"));
    }
}
