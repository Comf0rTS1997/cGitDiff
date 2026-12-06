using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>The hosting services whose commit page address the app knows how to build.</summary>
public enum HistoryRemoteHost
{
    GitHub,
    GitLab,
    AzureDevOps,
}

/// <summary>The web address of a repository on a known host, from which commit pages are built.</summary>
public sealed record HistoryRemoteLink(HistoryRemoteHost Host, string WebBase)
{
    private const string GitHubCommitPath = "/commit/";
    private const string GitLabCommitPath = "/-/commit/";
    private const string AzureCommitPath = "/commit/";

    public Uri CommitUri(GitObjectId id)
    {
        string path = Host == HistoryRemoteHost.GitLab ? GitLabCommitPath : Host == HistoryRemoteHost.GitHub ? GitHubCommitPath : AzureCommitPath;
        return new Uri(WebBase + path + id);
    }
}
