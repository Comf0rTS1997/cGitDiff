using cGitDiff.Core.Commit;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Undo;
using cGitDiff.Tests.History;

namespace cGitDiff.Tests.Git;

/// <summary>Every git call runs with log.showSignature off, so a user config that shows signatures cannot garble any output the app parses.</summary>
public sealed class GitSignatureOverrideTests : IDisposable
{
    private const string OverrideConfig = "log.showSignature=false";
    private const string ShowSignatureSection = "\n[log]\n\tshowSignature = true\n";

    private readonly TempRepo repo = TempRepo.Init();
    private readonly string folder = TempDirectory.Create("signature-override");

    public void Dispose()
    {
        repo.Dispose();
        TempDirectory.Delete(folder);
    }

    [Fact]
    public async Task The_last_commit_message_is_only_the_message_when_the_global_config_shows_signatures()
    {
        GitTestContext context = ContextWhoseGlobalConfigShowsSignatures();
        HistorySigning.Configure(repo);
        HistorySigning.CommitSigned(repo, "a.txt", "signed message");
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        string? message = await new CommitService(context.Clients).GetLastCommitMessageAsync(repoContext, CancellationToken.None);

        Assert.Equal("signed message", message);
    }

    [Fact]
    public async Task The_undo_reflog_reader_parses_signed_commits_when_the_global_config_shows_signatures()
    {
        GitTestContext context = ContextWhoseGlobalConfigShowsSignatures();
        HistorySigning.Configure(repo);
        repo.CommitFile("a.txt", "1", "plain");
        HistorySigning.CommitSigned(repo, "b.txt", "signed one");
        RepoContext repoContext = await context.OpenAsync(repo.Path);

        IReadOnlyList<UndoReflogEntry> entries = await new UndoReflogReader(context.Clients).ReadAsync(repoContext, "HEAD", 10, CancellationToken.None);

        Assert.Equal(2, entries.Count);
        Assert.Equal(repo.Head, entries[0].Id);
        Assert.Contains("signed one", entries[0].Subject, StringComparison.Ordinal);
    }

    [Fact]
    public void Any_command_starts_git_with_the_override_before_the_subcommand()
    {
        GitEnvironment environment = GitTestContext.Shared.GitEnv;

        var read = GitStartInfoBuilder.Build(environment, repo.ReadRequestFor("branch", "--list"));
        var write = GitStartInfoBuilder.Build(environment, repo.WriteRequestFor("tag", "t1"));

        Assert.Equal(["-c", OverrideConfig, "branch", "--list"], read.ArgumentList);
        Assert.Equal(["-c", OverrideConfig, "tag", "t1"], write.ArgumentList);
    }

    private GitTestContext ContextWhoseGlobalConfigShowsSignatures()
    {
        var context = new GitTestContext();
        string config = Path.Combine(folder, "gitconfig");
        File.WriteAllText(config, File.ReadAllText(GitTestEnvironment.GlobalConfigPath) + ShowSignatureSection);
        context.GitEnv.SetVariable("GIT_CONFIG_GLOBAL", config);
        return context;
    }
}
