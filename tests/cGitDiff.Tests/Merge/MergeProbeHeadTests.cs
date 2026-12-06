using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Merge;

/// <summary>The probe tells a repository without commits from a HEAD that failed to read for a moment.</summary>
public sealed class MergeProbeHeadTests : IDisposable
{
    private const string VerifyArgument = "--verify";

    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly List<GitRequest> requests = [];

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_detached_head_that_failed_to_resolve_once_is_read_again()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.Git("checkout", "--detach");
        MergeProbe probe = ProbeWhoseHeadReadFails(1);
        RepoContext context = await ops.OpenAsync(repo);

        MergeSnapshot snapshot = await probe.CaptureAsync(context, CancellationToken.None);

        Assert.Equal(repo.Head, snapshot.Head);
        Assert.Equal(2, HeadReads());
    }

    [Fact]
    public async Task A_repository_without_commits_has_an_empty_head_and_is_not_read_again()
    {
        MergeProbe probe = ProbeWhoseHeadReadFails(0);
        RepoContext context = await ops.OpenAsync(repo);

        MergeSnapshot snapshot = await probe.CaptureAsync(context, CancellationToken.None);

        Assert.True(snapshot.Head.IsEmpty);
        Assert.Equal(1, HeadReads());
    }

    [Fact]
    public async Task A_detached_head_that_never_resolves_is_an_error_after_a_few_reads()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.Git("checkout", "--detach");
        MergeProbe probe = ProbeWhoseHeadReadFails(int.MaxValue);
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => probe.CaptureAsync(context, CancellationToken.None));

        Assert.Equal("HEAD could not be read.", error.Message);
        Assert.Equal(5, HeadReads());
    }

    private MergeProbe ProbeWhoseHeadReadFails(int times)
    {
        int remaining = times;
        var clients = new OpsDecoratedClients(
            ops.Context.Clients,
            async (request, run) =>
            {
                lock (requests)
                {
                    requests.Add(request);
                }

                if (IsHeadRead(request) && Interlocked.Decrement(ref remaining) >= 0)
                {
                    return new GitResult(1, ReadOnlyMemory<byte>.Empty, string.Empty, TimeSpan.Zero);
                }

                return await run();
            });
        return new MergeProbe(clients, ops.States);
    }

    private int HeadReads()
    {
        lock (requests)
        {
            return requests.Count(IsHeadRead);
        }
    }

    private static bool IsHeadRead(GitRequest request)
    {
        return request.Args.Contains(VerifyArgument);
    }
}
