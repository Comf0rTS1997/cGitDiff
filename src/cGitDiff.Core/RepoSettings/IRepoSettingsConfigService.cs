using cGitDiff.Core.Repo;

namespace cGitDiff.Core.RepoSettings;

/// <summary>Reads and writes the per-repository identity in the local git config.</summary>
public interface IRepoSettingsConfigService
{
    Task<RepoSettingsIdentity> GetIdentityAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Sets the local user.name and user.email; a blank value removes that override so the global one applies.</summary>
    Task SetIdentityAsync(RepoContext repo, string name, string email, CancellationToken cancellationToken);

    /// <summary>Removes both local overrides.</summary>
    Task UseGlobalIdentityAsync(RepoContext repo, CancellationToken cancellationToken);
}
