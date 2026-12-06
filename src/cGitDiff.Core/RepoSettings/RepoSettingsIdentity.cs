namespace cGitDiff.Core.RepoSettings;

/// <summary>The commit identity of one repository: what its own config sets and what git would use.</summary>
public sealed record RepoSettingsIdentity(string? LocalName, string? LocalEmail, string? EffectiveName, string? EffectiveEmail)
{
    public bool HasLocalOverride => LocalName is not null || LocalEmail is not null;
}
