namespace cGitDiff.Core.Lfs;

/// <summary>A path pattern that .gitattributes sends through Git LFS; Source is the attributes file that holds it.</summary>
public sealed record LfsPattern(string Pattern, string Source, bool IsLockable);
