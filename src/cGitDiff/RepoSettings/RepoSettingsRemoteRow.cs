using cGitDiff.Core.RepoSettings;

namespace cGitDiff.RepoSettings;

/// <summary>One remote of the Remotes list.</summary>
public sealed class RepoSettingsRemoteRow
{
    public RepoSettingsRemoteRow(RepoSettingsRemoteInfo remote)
    {
        Remote = remote;
    }

    public RepoSettingsRemoteInfo Remote { get; }

    public string Name => Remote.Name;

    public string Url => Remote.FetchUrl ?? "(no URL)";

    public string PushUrlText => Remote.PushUrl is { } push ? $"push: {push}" : string.Empty;

    public bool HasPushUrl => Remote.PushUrl is not null;

    public string BranchesText => Remote.BranchCount == 1 ? "1 branch" : $"{Remote.BranchCount} branches";
}
