using System.Runtime.CompilerServices;

namespace cGitDiff.Core.Git;

/// <summary>Runs git.exe, one process per request, and is the only place that starts a git process.</summary>
public sealed partial class GitRunner
{
    private readonly GitEnvironment environment;

    public GitRunner(GitEnvironment environment)
    {
        this.environment = environment;
    }

    public async Task<GitResult> RunAsync(GitRequest request, CancellationToken cancellationToken)
    {
        GitResult result = await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(request, result);
        return result;
    }

    public async Task<GitResult> ExecuteAsync(GitRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CancellationToken token = TokenFor(request, cancellationToken);
        await using RunningProcess process = RunningProcess.Start(GitStartInfoBuilder.Build(environment, request), request, token);
        var stdout = new MemoryStream();
        await process.Stdout.CopyToAsync(stdout, token).ConfigureAwait(false);
        ProcessExit exit = await process.CompleteAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();

        if (exit.StdinError is not null && request.Accepts(exit.ExitCode))
        {
            throw exit.StdinError;
        }

        return new GitResult(exit.ExitCode, stdout.GetBuffer().AsMemory(0, (int)stdout.Length), exit.Stderr, exit.Duration);
    }

    public async IAsyncEnumerable<GitRecord> StreamAsync(
        GitRequest request,
        GitStreamOutcome outcome,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CancellationToken token = TokenFor(request, cancellationToken);
        await using RunningProcess process = StartTracked(request, outcome, token);
        using var reader = new GitRecordReader(process.Stdout, request.Delimiter);

        try
        {
            while (await reader.ReadNextAsync(token).ConfigureAwait(false))
            {
                yield return reader.Current;
            }

            ProcessExit exit = await process.CompleteAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Complete(request, outcome, exit);
        }
        finally
        {
            if (outcome.State == GitRunState.Running)
            {
                outcome.State = token.IsCancellationRequested ? GitRunState.Cancelled : GitRunState.Abandoned;
            }
        }
    }

    // A running write ignores the token: killing git skips its lock cleanup and leaves .git/index.lock behind.
    private static CancellationToken TokenFor(GitRequest request, CancellationToken cancellationToken)
    {
        return request.CancelKillsProcess ? cancellationToken : CancellationToken.None;
    }

    public void EnsureSuccess(GitRequest request, GitResult result)
    {
        if (!request.Accepts(result.ExitCode))
        {
            throw new GitError(request.Args, result.ExitCode, result.Stderr);
        }
    }

    private RunningProcess StartTracked(GitRequest request, GitStreamOutcome outcome, CancellationToken cancellationToken)
    {
        try
        {
            return RunningProcess.Start(GitStartInfoBuilder.Build(environment, request), request, cancellationToken);
        }
        catch (GitError ex)
        {
            outcome.State = GitRunState.Failed;
            outcome.Stderr = ex.Message;
            throw;
        }
    }

    private static void Complete(GitRequest request, GitStreamOutcome outcome, ProcessExit exit)
    {
        outcome.ExitCode = exit.ExitCode;
        outcome.Stderr = exit.Stderr;
        outcome.Duration = exit.Duration;

        if (!request.Accepts(exit.ExitCode))
        {
            outcome.State = GitRunState.Failed;
            throw new GitError(request.Args, exit.ExitCode, exit.Stderr);
        }

        if (exit.StdinError is not null)
        {
            outcome.State = GitRunState.Failed;
            throw exit.StdinError;
        }

        outcome.State = GitRunState.Succeeded;
    }
}
