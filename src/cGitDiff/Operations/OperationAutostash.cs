using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Operations;

/// <summary>Lets the operation runner stash around a retry through the Core autostash helper.</summary>
public sealed class OperationAutostash : IOperationAutostash
{
    private readonly IStashAutostashService autostash;

    public OperationAutostash(IStashAutostashService autostash)
    {
        this.autostash = autostash;
    }

    public bool IsAvailable => true;

    public Task<StashAutostashOutcome> RunAroundAsync(RepoContext repo, Func<Task> action, CancellationToken cancellationToken)
    {
        return autostash.StashAroundAsync(repo, action, cancellationToken);
    }
}
