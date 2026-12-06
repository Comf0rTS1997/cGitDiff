namespace cGitDiff.Core.RepoSettings;

/// <summary>One configured remote; PushUrl is null when pushes go to the fetch URL.</summary>
public sealed record RepoSettingsRemoteInfo(string Name, string? FetchUrl, string? PushUrl, int BranchCount);
