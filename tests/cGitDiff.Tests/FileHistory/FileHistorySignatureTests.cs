using cGitDiff.Core.Blame;
using cGitDiff.Core.FileHistory;
using cGitDiff.Tests.Blame;
using cGitDiff.Tests.History;

namespace cGitDiff.Tests.FileHistory;

/// <summary>The file history is read with git's signature output off, so a user config that shows signatures cannot garble it.</summary>
public sealed class FileHistorySignatureTests : IDisposable
{
    private const string ShowSignatures = "log.showSignature=true";

    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameTestKit kit = BlameTestKit.Create();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task The_history_of_a_file_keeps_its_signed_commits_when_the_users_config_shows_signatures()
    {
        HistorySigning.Configure(repo);
        repo.Git("config", "log.showSignature", "true");
        GitObjectId plain = repo.CommitFile("f.txt", "1", "plain");
        GitObjectId signed = HistorySigning.CommitSigned(repo, "f.txt", "signed edit");
        Assert.Contains("signature", repo.Git("-c", ShowSignatures, "log", "-1", "--format=%H", signed.ToString()), StringComparison.OrdinalIgnoreCase);

        List<FileHistoryEntry> entries = await kit.HistoryAsync(repo, "f.txt", null);

        Assert.Equal([signed, plain], entries.Select(entry => entry.Header.Id).ToArray());
        Assert.Equal(["signed edit", "plain"], entries.Select(entry => entry.Header.Subject).ToArray());
        Assert.All(entries, entry => Assert.Equal("f.txt", entry.Path));
    }
}
