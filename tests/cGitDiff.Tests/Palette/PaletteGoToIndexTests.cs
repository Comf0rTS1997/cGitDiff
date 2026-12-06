using cGitDiff.Core.Repo;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.Palette;

public sealed class PaletteGoToIndexTests : IDisposable
{
    private readonly FakeWorkspace workspace = new();
    private readonly FakeGitClient git = new();
    private readonly PaletteGoToIndex index;

    public PaletteGoToIndexTests()
    {
        git.Stdout = request => request.Args[0] == "ls-files" ? "README.md\0src/a.cs\0" : string.Empty;
        index = new PaletteGoToIndex(workspace, git, new NoRefs());
        workspace.Focus(ShellSnapshots.Repo);
    }

    public void Dispose()
    {
        index.Dispose();
    }

    [Fact]
    public async Task TheTrackedFiles_AreReadOncePerChangeOfTheIndex()
    {
        await index.LoadAsync(CancellationToken.None);
        await index.LoadAsync(CancellationToken.None);
        Assert.Single(git.Requests, request => request.Args[0] == "ls-files");

        workspace.RequestRefresh(RepoChangeFlags.Index);
        var data = await index.LoadAsync(CancellationToken.None);

        Assert.Equal(["README.md", "src/a.cs"], data.Files);
        Assert.Equal(2, git.Requests.Count(request => request.Args[0] == "ls-files"));
    }

    [Fact]
    public async Task AFailedRead_IsNotCached_SoTheNextOpenTriesAgain()
    {
        git.FailWith = new GitError(["ls-files"], 128, "fatal: index file corrupt");

        await Assert.ThrowsAsync<GitError>(() => index.LoadAsync(CancellationToken.None));

        git.FailWith = null;
        var data = await index.LoadAsync(CancellationToken.None);
        Assert.Equal(2, data.Files.Count);
    }

    private sealed class NoRefs : IRepoRefService
    {
        public Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken)
        {
            return Task.FromResult(new RepoRefs([], [], [], new RepoHeadInfo("main", GitObjectId.Empty), null));
        }
    }
}
