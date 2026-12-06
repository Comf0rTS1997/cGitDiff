using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.RepoSettings;

/// <summary>Reads and writes user.name and user.email with git config, always in the local scope.</summary>
public sealed class RepoSettingsConfigService : IRepoSettingsConfigService
{
    private const string IdentityPattern = @"^user\.(name|email)$";
    private const string NameLabel = "The name";
    private const string EmailLabel = "The email";
    private const int NoMatchExitCode = 1;
    private const int KeyMissingExitCode = 5;

    private readonly IGitClientFactory clients;

    public RepoSettingsConfigService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<RepoSettingsIdentity> GetIdentityAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("config", "-z", "--show-scope", "--get-regexp", IdentityPattern) with { AcceptedExitCodes = [NoMatchExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return RepoSettingsIdentityParser.Parse(result.StdoutText);
    }

    public async Task SetIdentityAsync(RepoContext repo, string name, string email, CancellationToken cancellationToken)
    {
        await WriteKeyAsync(repo, RepoSettingsIdentityParser.NameKey, name, NameLabel, cancellationToken).ConfigureAwait(false);
        await WriteKeyAsync(repo, RepoSettingsIdentityParser.EmailKey, email, EmailLabel, cancellationToken).ConfigureAwait(false);
    }

    public async Task UseGlobalIdentityAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        await UnsetKeyAsync(repo, RepoSettingsIdentityParser.NameKey, cancellationToken).ConfigureAwait(false);
        await UnsetKeyAsync(repo, RepoSettingsIdentityParser.EmailKey, cancellationToken).ConfigureAwait(false);
    }

    private Task WriteKeyAsync(RepoContext repo, string key, string value, string label, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return UnsetKeyAsync(repo, key, cancellationToken);
        }

        GitRequest request = repo.WriteRequest("config", "--local", key, MergeArgument.Require(value.Trim(), label));
        return clients.For(repo).RunAsync(request, cancellationToken);
    }

    private Task UnsetKeyAsync(RepoContext repo, string key, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("config", "--local", "--unset", key) with { AcceptedExitCodes = [KeyMissingExitCode] };
        return clients.For(repo).RunAsync(request, cancellationToken);
    }
}
