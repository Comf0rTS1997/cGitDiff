using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Rebase;

namespace cGitDiff.Tests.Conflict;

/// <summary>Records what the empty state's button asked to continue, and answers with a set outcome.</summary>
public sealed class ConflictFakeContinuation : IRebaseContinuation
{
    public List<RepoStateKind> Continued { get; } = [];

    public MergeOperationOutcome Outcome { get; set; } = MergeOperationOutcome.Completed;

    public Task<MergeOperationOutcome> ContinueAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        Continued.Add(kind);
        return Task.FromResult(Outcome);
    }

    public Task<MergeOperationOutcome> SkipAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        return Task.FromResult(Outcome);
    }
}
