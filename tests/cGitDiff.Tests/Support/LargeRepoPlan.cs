namespace cGitDiff.Tests.Support;

/// <summary>A generated `git fast-import` stream and the shape it produces.</summary>
public sealed record LargeRepoPlan(byte[] Stream, int Commits, int Merges, int Branches, int Tags);
