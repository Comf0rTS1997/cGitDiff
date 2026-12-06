using System.Text.RegularExpressions;

namespace cGitDiff.Core.History;

/// <summary>Turns the url of a git remote into the web address of its repository for GitHub, GitLab and Azure DevOps.</summary>
public static partial class HistoryRemoteLinkParser
{
    private const string GitSuffix = ".git";
    private const string AzureHost = "dev.azure.com";
    private const string AzureSshHost = "ssh.dev.azure.com";
    private const string VisualStudioHostSuffix = ".visualstudio.com";
    private const string VisualStudioSshHost = "vs-ssh.visualstudio.com";
    private const string AzureSshPrefix = "v3/";
    private const string AzureGitSegment = "_git";
    private const string GitHubMarker = "github";
    private const string GitLabMarker = "gitlab";
    private const int AzureSshPartCount = 3;

    public static HistoryRemoteLink? TryParse(string remoteUrl)
    {
        if (!TrySplit(remoteUrl.Trim(), out string host, out string origin, out string path))
        {
            return null;
        }

        string repoPath = Normalize(path);
        string lowerHost = host.ToLowerInvariant();

        if (lowerHost == AzureHost || lowerHost == AzureSshHost || lowerHost == VisualStudioSshHost || lowerHost.EndsWith(VisualStudioHostSuffix, StringComparison.Ordinal))
        {
            return ParseAzure(origin, repoPath);
        }

        if (lowerHost.Contains(GitLabMarker, StringComparison.Ordinal))
        {
            return new HistoryRemoteLink(HistoryRemoteHost.GitLab, $"{origin}/{repoPath}");
        }

        return lowerHost.Contains(GitHubMarker, StringComparison.Ordinal)
            ? new HistoryRemoteLink(HistoryRemoteHost.GitHub, $"{origin}/{repoPath}")
            : null;
    }

    private static HistoryRemoteLink? ParseAzure(string origin, string repoPath)
    {
        if (repoPath.StartsWith(AzureSshPrefix, StringComparison.Ordinal))
        {
            string[] parts = repoPath[AzureSshPrefix.Length..].Split('/');
            return parts.Length == AzureSshPartCount
                ? new HistoryRemoteLink(HistoryRemoteHost.AzureDevOps, $"https://{AzureHost}/{parts[0]}/{parts[1]}/{AzureGitSegment}/{parts[2]}")
                : null;
        }

        return repoPath.Contains($"/{AzureGitSegment}/", StringComparison.Ordinal) || repoPath.StartsWith($"{AzureGitSegment}/", StringComparison.Ordinal)
            ? new HistoryRemoteLink(HistoryRemoteHost.AzureDevOps, $"{origin}/{repoPath}")
            : null;
    }

    private static string Normalize(string path)
    {
        string trimmed = path.Trim('/');
        return trimmed.EndsWith(GitSuffix, StringComparison.OrdinalIgnoreCase) ? trimmed[..^GitSuffix.Length] : trimmed;
    }

    // The web origin keeps the scheme and port of an http(s) remote; other transports map to https on the default port.
    private static bool TrySplit(string url, out string host, out string origin, out string path)
    {
        host = string.Empty;
        origin = string.Empty;
        path = string.Empty;

        if (url.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Host.Length == 0)
            {
                return false;
            }

            host = uri.Host;
            origin = uri.Scheme is "http" or "https" ? $"{uri.Scheme}://{uri.Authority}" : $"https://{uri.Host}";
            path = uri.AbsolutePath;
            return true;
        }

        Match scp = ScpLike().Match(url);

        if (!scp.Success)
        {
            return false;
        }

        host = scp.Groups["host"].Value;
        origin = $"https://{host}";
        path = scp.Groups["path"].Value;
        return true;
    }

    [GeneratedRegex(@"^(?:[^@/\s]+@)?(?<host>[^:/\s]+):(?<path>.+)$")]
    private static partial Regex ScpLike();
}
