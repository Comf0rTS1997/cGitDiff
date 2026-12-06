namespace cGitDiff.Core.Patch;

/// <summary>One file a patch touches; the counts are zero for a binary file.</summary>
public sealed record PatchFileChange(string Path, int Added, int Deleted, bool IsBinary);
