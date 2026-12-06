using System.Text;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Commit;

/// <summary>Creates commits with the message on stdin, so no quoting or length limit gets in the way.</summary>
public sealed class CommitService : ICommitService
{
    private const string NothingToCommitMessage = "There is nothing to commit. Stage some changes first.";
    private const string NoCommitsYetText = "does not have any commits yet";
    private const int NoStagedChangesExitCode = 0;
    private const int StagedChangesExitCode = 1;
    private const int CommitRefusedExitCode = 1;
    private const char CommentMarker = '#';
    private static readonly string[] PendingMessageFiles = ["MERGE_MSG", "SQUASH_MSG"];

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly IGitClientFactory clients;

    public CommitService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<CommitResult> CommitAsync(RepoContext repo, CommitRequest request, CancellationToken cancellationToken)
    {
        IGitClient client = clients.For(repo);
        GitRequest commit = repo.WriteRequest([.. BuildArguments(request)]) with { Stdin = Utf8.GetBytes(request.Message) };

        try
        {
            await client.RunAsync(commit, cancellationToken).ConfigureAwait(false);
        }
        catch (GitError error) when (!request.Amend && error.ExitCode == CommitRefusedExitCode && string.IsNullOrWhiteSpace(error.Stderr))
        {
            // git prints "nothing to commit" on stdout, so the error has no text to show.
            await ThrowIfNothingStagedAsync(client, repo, error, cancellationToken).ConfigureAwait(false);
            throw;
        }

        GitResult head = await client.RunAsync(repo.ReadRequest("rev-parse", "--verify", "HEAD"), cancellationToken).ConfigureAwait(false);
        return new CommitResult(GitObjectId.Parse(head.StdoutText.Trim()), FirstLine(request.Message));
    }

    public async Task<string?> GetLastCommitMessageAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        try
        {
            GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest("log", "-1", "--format=%B"), cancellationToken).ConfigureAwait(false);
            return result.StdoutText.TrimEnd();
        }
        catch (GitError error) when (error.Stderr.Contains(NoCommitsYetText, StringComparison.Ordinal))
        {
            return null;
        }
    }

    public async Task<string?> GetPendingMessageAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        foreach (string name in PendingMessageFiles)
        {
            string path = Path.Combine(repo.GitDir, name);

            if (!File.Exists(path))
            {
                continue;
            }

            string text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            string message = StripComments(text);

            if (message.Length > 0)
            {
                return message;
            }
        }

        return null;
    }

    private static IEnumerable<string> BuildArguments(CommitRequest request)
    {
        yield return "commit";
        yield return "-F";
        yield return "-";

        if (request.Amend)
        {
            yield return "--amend";
        }

        if (request.SignOff)
        {
            yield return "--signoff";
        }

        if (request.NoVerify)
        {
            yield return "--no-verify";
        }
    }

    private static async Task ThrowIfNothingStagedAsync(IGitClient client, RepoContext repo, GitError refusal, CancellationToken cancellationToken)
    {
        GitRequest check = repo.ReadRequest("diff", "--cached", "--quiet") with { AcceptedExitCodes = [StagedChangesExitCode] };
        GitResult result = await client.RunAsync(check, cancellationToken).ConfigureAwait(false);

        if (result.ExitCode == NoStagedChangesExitCode)
        {
            throw new GitError(refusal.Args, refusal.ExitCode, refusal.Stderr, NothingToCommitMessage);
        }
    }

    private static string StripComments(string text)
    {
        IEnumerable<string> lines = text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => !line.StartsWith(CommentMarker));
        return string.Join('\n', lines).Trim();
    }

    private static string FirstLine(string message)
    {
        int end = message.IndexOf('\n');
        return (end < 0 ? message : message[..end]).Trim();
    }
}
