using cGitDiff.Core.Conflict;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Conflict;

/// <summary>The real conflict service, except that a test can fail or hold the read of one path.</summary>
public sealed class ConflictScriptedService : IConflictService
{
    private readonly IConflictService inner;

    public ConflictScriptedService(IConflictService inner)
    {
        this.inner = inner;
    }

    /// <summary>The path whose read throws a git error.</summary>
    public string? FailPath { get; set; }

    /// <summary>The path whose read waits until the test completes the gate.</summary>
    public string? HoldPath { get; set; }

    /// <summary>The tool the last merge tool run was asked for; null when git was left to choose.</summary>
    public string? LastTool { get; private set; }

    public bool LaunchedMergeTool { get; private set; }

    public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<IReadOnlyList<ConflictFileEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return inner.ListAsync(repo, cancellationToken);
    }

    public async Task<ConflictFileContent> ReadAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        if (path == FailPath)
        {
            throw new GitError(["cat-file"], 128, "fatal: bad file", "bad file");
        }

        if (path == HoldPath)
        {
            await Gate.Task.WaitAsync(cancellationToken);
        }

        return await inner.ReadAsync(repo, path, cancellationToken);
    }

    public Task MarkResolvedAsync(RepoContext repo, string path, string resolvedText, CancellationToken cancellationToken)
    {
        return inner.MarkResolvedAsync(repo, path, resolvedText, cancellationToken);
    }

    public Task TakeAsync(RepoContext repo, string path, ConflictSide side, CancellationToken cancellationToken)
    {
        return inner.TakeAsync(repo, path, side, cancellationToken);
    }

    public Task KeepAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        return inner.KeepAsync(repo, path, cancellationToken);
    }

    public Task DeleteAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        return inner.DeleteAsync(repo, path, cancellationToken);
    }

    public Task LaunchMergeToolAsync(RepoContext repo, string path, string? tool, CancellationToken cancellationToken)
    {
        LastTool = tool;
        LaunchedMergeTool = true;
        return Task.CompletedTask;
    }
}
