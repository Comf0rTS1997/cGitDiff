namespace cGitDiff.Tests.Support;

/// <summary>What one cached perf repository holds: its cache folder, history shape, stash count and reflog-only commit chains.</summary>
public sealed record PerfRepoSpec(string FolderName, LargeRepoOptions Options, int StashCount, int LostChains);
