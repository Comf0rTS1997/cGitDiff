namespace cGitDiff.Core.Git;

/// <summary>The one door to git for one repository: logged, writes serialized, reads concurrent.</summary>
public interface IGitClient
{
    /// <summary>Runs a request to completion and throws GitError on an unaccepted exit code.</summary>
    Task<GitResult> RunAsync(GitRequest request, CancellationToken cancellationToken);

    /// <summary>Streams stdout as delimited records, each valid only until the next MoveNextAsync.</summary>
    IAsyncEnumerable<GitRecord> StreamAsync(GitRequest request, CancellationToken cancellationToken);
}
