using cGitDiff.Core.Repo;
using cGitDiff.Core.Tag;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Tag;

public sealed class TagPushLandedTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public TagPushLandedTests()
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
    public async Task A_cancel_that_arrives_after_the_tag_reached_the_remote_is_not_reported_as_cancelled()
    {
        repo.Tag("v1");
        TagService tags = TagsWhere(cancelAfterGitRan: true, listingFails: false);
        RepoContext context = await ops.OpenAsync(repo);

        await tags.PushAsync(context, "origin", "v1", null, CancellationToken.None);

        Assert.Equal("v1", origin.Git("tag", "--list"));
    }

    [Fact]
    public async Task The_landed_check_also_works_for_an_annotated_tag()
    {
        repo.AnnotatedTag("v2", "second release");
        TagService tags = TagsWhere(cancelAfterGitRan: true, listingFails: false);
        RepoContext context = await ops.OpenAsync(repo);

        await tags.PushAsync(context, "origin", "v2", null, CancellationToken.None);

        Assert.Equal("v2", origin.Git("tag", "--list"));
    }

    [Fact]
    public async Task A_cancel_that_stopped_the_push_before_the_tag_landed_is_still_a_cancel()
    {
        repo.Tag("v1");
        TagService tags = TagsWhere(cancelAfterGitRan: false, listingFails: false);
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tags.PushAsync(context, "origin", "v1", null, CancellationToken.None));

        Assert.Equal(string.Empty, origin.Git("tag", "--list"));
    }

    [Fact]
    public async Task When_the_remote_cannot_be_asked_the_cancel_stays_a_cancel()
    {
        repo.Tag("v1");
        TagService tags = TagsWhere(cancelAfterGitRan: true, listingFails: true);
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tags.PushAsync(context, "origin", "v1", null, CancellationToken.None));
    }

    [Fact]
    public async Task A_remote_tag_with_the_same_name_but_another_object_does_not_count_as_landed()
    {
        repo.Tag("v1");
        repo.CommitFile("a.txt", "two\n", "second");
        repo.Git("tag", "v1-other");
        repo.Git("push", "origin", "refs/tags/v1-other:refs/tags/v1");
        TagService tags = TagsWhere(cancelAfterGitRan: false, listingFails: false);
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tags.PushAsync(context, "origin", "v1", null, CancellationToken.None));
    }

    private TagService TagsWhere(bool cancelAfterGitRan, bool listingFails)
    {
        var clients = new OpsDecoratedClients(
            ops.Context.Clients,
            async (request, run) =>
            {
                string verb = request.Args.Count > 0 ? request.Args[0] : string.Empty;

                if (verb == "ls-remote" && listingFails)
                {
                    throw new GitError(request.Args, 128, "fatal: unable to access remote");
                }

                if (verb == "push" && !cancelAfterGitRan)
                {
                    throw new OperationCanceledException();
                }

                GitResult result = await run();
                return verb == "push" ? throw new OperationCanceledException() : result;
            });
        return new TagService(clients);
    }
}
