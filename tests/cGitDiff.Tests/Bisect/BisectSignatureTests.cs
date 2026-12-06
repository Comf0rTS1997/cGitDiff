using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.History;

namespace cGitDiff.Tests.Bisect;

/// <summary>The bisect headers are read with git's signature output off, so a user config that shows signatures cannot garble them.</summary>
public sealed class BisectSignatureTests : IDisposable
{
    private const string ShowSignatures = "log.showSignature=true";

    private readonly BisectTestServices bisect = BisectTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task The_headers_of_signed_commits_are_read_when_the_users_config_shows_signatures()
    {
        HistorySigning.Configure(repo);
        repo.Git("config", "log.showSignature", "true");
        GitObjectId plain = repo.CommitFile("a.txt", "1", "plain");
        GitObjectId signed = HistorySigning.CommitSigned(repo, "b.txt", "signed one");
        Assert.Contains("signature", repo.Git("-c", ShowSignatures, "log", "-1", "--format=%H", signed.ToString()), StringComparison.OrdinalIgnoreCase);
        RepoContext context = await bisect.OpenAsync(repo);

        IReadOnlyDictionary<GitObjectId, HistoryCommitHeader> headers = await bisect.Reader.ReadHeadersAsync(context, [plain, signed], CancellationToken.None);

        Assert.Equal(2, headers.Count);
        Assert.Equal("signed one", headers[signed].Subject);
        Assert.Equal("plain", headers[plain].Subject);
    }
}
