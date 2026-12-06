using cGitDiff.Core.Bisect;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Tests.Bisect;

/// <summary>The bisect stash is popped by its commit id, because its index moves whenever another stash is made or dropped.</summary>
public sealed class BisectAutostashByIdTests : IDisposable
{
    private readonly BisectTestServices bisect = BisectTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly PopRecorder recorder;
    private readonly BisectAutostash autostash;

    public BisectAutostashByIdTests()
    {
        repo.CommitFile("f.txt", "base\n", "base");
        recorder = new PopRecorder(bisect.Stashes);
        autostash = new BisectAutostash(recorder, bisect.States);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task The_remembered_stash_is_popped_by_id_even_after_another_stash_pushed_it_down_the_list()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        Assert.True(await autostash.StashAsync(context, CancellationToken.None));
        GitObjectId ours = (await bisect.Stashes.ListAsync(context, CancellationToken.None))[0].Id;
        repo.Write("f.txt", "later\n");
        repo.Stash("another stash");

        BisectStashRestore restore = await autostash.RestoreAsync(context);

        Assert.Equal(BisectStashOutcome.Restored, restore.Outcome);
        Assert.Equal([ours], recorder.PoppedIds);
        Assert.Equal("my work\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
        Assert.Contains("another stash", repo.Git("stash", "list"));
        Assert.Single(repo.Git("stash", "list").Split('\n'));
    }

    [Fact]
    public async Task A_stash_somebody_else_dropped_is_nothing_to_restore_and_not_a_failure()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        Assert.True(await autostash.StashAsync(context, CancellationToken.None));
        repo.Git("stash", "drop");

        BisectStashRestore restore = await autostash.RestoreAsync(context);

        Assert.Equal(BisectStashOutcome.NotUsed, restore.Outcome);
        Assert.Null(restore.Note);
    }

    private sealed class PopRecorder : IStashService
    {
        private readonly IStashService inner;

        public PopRecorder(IStashService inner)
        {
            this.inner = inner;
        }

        public List<GitObjectId> PoppedIds { get; } = [];

        public Task<IReadOnlyList<StashEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken) => inner.ListAsync(repo, cancellationToken);

        public Task<bool> PushAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken) => inner.PushAsync(repo, request, cancellationToken);

        public Task<MergeOperationOutcome> ApplyAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken) => inner.ApplyAsync(repo, stash, mode, cancellationToken);

        public Task<MergeOperationOutcome> PopAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
        {
            PoppedIds.Add(stash);
            return inner.PopAsync(repo, stash, mode, cancellationToken);
        }

        public Task DropAsync(RepoContext repo, int index, CancellationToken cancellationToken) => inner.DropAsync(repo, index, cancellationToken);

        public Task BranchAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken) => inner.BranchAsync(repo, index, branchName, cancellationToken);

        public Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, int index, CancellationToken cancellationToken) => inner.GetFilesAsync(repo, index, cancellationToken);
    }
}
