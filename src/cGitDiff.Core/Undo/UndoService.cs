using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Undo;

/// <summary>Plans an undo from the reflog and runs it only when the repository still matches the plan.</summary>
public sealed class UndoService : IUndoService
{
    private const string StalePlanMessage = "The repository changed since this undo was planned, so nothing was undone.";

    private readonly IGitClientFactory clients;
    private readonly UndoPlanner planner;

    public UndoService(IGitClientFactory clients, RepoStateReader states, GitCommandLog log)
    {
        this.clients = clients;
        planner = new UndoPlanner(clients, states, log);
    }

    public Task<UndoPlan?> GetPlanAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return planner.PlanAsync(repo, cancellationToken);
    }

    public async Task UndoAsync(RepoContext repo, UndoPlan plan, CancellationToken cancellationToken)
    {
        UndoPlan? fresh = await planner.PlanAsync(repo, cancellationToken).ConfigureAwait(false);

        if (fresh is null || !IsSamePlan(plan, fresh))
        {
            throw new GitError([], GitError.NotStartedExitCode, string.Empty, StalePlanMessage);
        }

        foreach (UndoStep step in fresh.Steps)
        {
            await clients.For(repo).RunAsync(repo.WriteRequest([.. step.Args]), cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsSamePlan(UndoPlan requested, UndoPlan fresh)
    {
        return requested.Kind == fresh.Kind
            && requested.Steps.Count == fresh.Steps.Count
            && requested.Steps.Zip(fresh.Steps).All(pair => pair.First.Args.SequenceEqual(pair.Second.Args));
    }
}
