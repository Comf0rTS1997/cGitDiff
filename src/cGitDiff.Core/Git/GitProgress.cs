namespace cGitDiff.Core.Git;

/// <summary>One progress report parsed from git's stderr; Percent is -1 when git gave none.</summary>
public readonly record struct GitProgress(string Phase, int Percent, long Current, long Total);
