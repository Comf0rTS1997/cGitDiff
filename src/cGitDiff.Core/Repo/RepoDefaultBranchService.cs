using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;

namespace cGitDiff.Core.Repo;

/// <summary>Keeps the default branch setting in the repository's own git config, local scope, under cgitdiff.defaultBranch.</summary>
public sealed class RepoDefaultBranchService : IRepoDefaultBranchService
{
    public const string ConfigKey = "cgitdiff.defaultBranch";

    private const string BranchLabel = "The default branch";
    private const int KeyMissingExitCode = 5;
    private const int UnsetExitCode = 1;

    private readonly IGitClientFactory clients;

    public RepoDefaultBranchService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    /// <summary>Reads the setting with git config, where exit code 1 only means unset, and gives null for unset or blank.</summary>
    public static async Task<string?> ReadAsync(IGitClientFactory clients, RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("config", "--local", "--get", ConfigKey) with { AcceptedExitCodes = [UnsetExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string value = result.ExitCode == 0 ? result.StdoutText.Trim() : string.Empty;
        return value.Length == 0 ? null : value;
    }

    public Task SetAsync(RepoContext repo, string branchName, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("config", "--local", ConfigKey, MergeArgument.Require(branchName.Trim(), BranchLabel));
        return clients.For(repo).RunAsync(request, cancellationToken);
    }

    public Task ResetToAutoAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("config", "--local", "--unset", ConfigKey) with { AcceptedExitCodes = [KeyMissingExitCode] };
        return clients.For(repo).RunAsync(request, cancellationToken);
    }
}
