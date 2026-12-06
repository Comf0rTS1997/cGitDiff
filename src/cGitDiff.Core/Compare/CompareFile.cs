using cGitDiff.Core.Diff;

namespace cGitDiff.Core.Compare;

/// <summary>One file of a comparison; an untracked file has no tracked diff, so it is shown as all added.</summary>
public sealed record CompareFile(DiffFileChange Change, bool IsUntracked);
