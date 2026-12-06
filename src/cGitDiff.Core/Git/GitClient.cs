using System.Runtime.CompilerServices;

namespace cGitDiff.Core.Git;

/// <summary>Logs every command, queues writes one at a time and lets reads run in parallel.</summary>
public sealed class GitClient : IGitClient
{
    private readonly GitRunner runner;
    private readonly GitCommandLog log;
    private readonly SemaphoreSlim writeGate = new(1, 1);

    public GitClient(string key, GitRunner runner, GitCommandLog log)
    {
        Key = key;
        this.runner = runner;
        this.log = log;
    }

    public string Key { get; }

    public async Task<GitResult> RunAsync(GitRequest request, CancellationToken cancellationToken)
    {
        if (request.Access == GitAccess.Read)
        {
            return await RunLoggedAsync(request, cancellationToken).ConfigureAwait(false);
        }

        await writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await RunLoggedAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            writeGate.Release();
        }
    }

    public async IAsyncEnumerable<GitRecord> StreamAsync(GitRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        bool queued = request.Access != GitAccess.Read;

        if (queued)
        {
            await writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        var outcome = new GitStreamOutcome();
        var preview = new GitStdoutPreview(request.Delimiter);
        DateTimeOffset startedAt = DateTimeOffset.Now;

        try
        {
            await foreach (GitRecord record in runner.StreamAsync(request, outcome, cancellationToken).ConfigureAwait(false))
            {
                preview.Append(record.Span);
                yield return record;
            }
        }
        finally
        {
            Record(request, startedAt, outcome, preview);

            if (queued)
            {
                writeGate.Release();
            }
        }
    }

    private async Task<GitResult> RunLoggedAsync(GitRequest request, CancellationToken cancellationToken)
    {
        DateTimeOffset startedAt = DateTimeOffset.Now;
        GitResult result;

        try
        {
            result = await runner.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Record(request, startedAt, new GitStreamOutcome { State = GitRunState.Cancelled }, new GitStdoutPreview(request.Delimiter));
            throw;
        }
        catch (Exception ex)
        {
            Record(request, startedAt, new GitStreamOutcome { State = GitRunState.Failed, Stderr = ex.Message }, new GitStdoutPreview(request.Delimiter));
            throw;
        }

        Record(request, startedAt, OutcomeOf(request, result), GitStdoutPreview.FromResult(result.Stdout.Span));
        runner.EnsureSuccess(request, result);
        return result;
    }

    private static string Truncate(string text, int limit)
    {
        return text.Length <= limit ? text : text[..limit];
    }

    private static GitStreamOutcome OutcomeOf(GitRequest request, GitResult result)
    {
        return new GitStreamOutcome
        {
            State = request.Accepts(result.ExitCode) ? GitRunState.Succeeded : GitRunState.Failed,
            ExitCode = result.ExitCode,
            Stderr = result.Stderr,
            Duration = result.Duration,
        };
    }

    private void Record(GitRequest request, DateTimeOffset startedAt, GitStreamOutcome outcome, GitStdoutPreview preview)
    {
        log.Add(new GitCommandLogEntry(
            Id: 0,
            StartedAt: startedAt,
            WorkingDirectory: request.WorkingDirectory,
            Args: request.Args,
            Access: request.Access,
            ExitCode: outcome.ExitCode,
            Duration: outcome.Duration,
            StdoutPreview: preview.ToString(),
            StdoutTruncated: preview.Truncated,
            Stderr: Truncate(outcome.Stderr, GitCommandLog.StderrLimit),
            State: outcome.State)
        {
            LaunchedArgs = GitStartInfoBuilder.ArgumentsOf(request),
        });
    }
}
