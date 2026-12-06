namespace cGitDiff.Core.Diff;

/// <summary>The diff of one file; RawHeader is the patch text before the first hunk, for building hunk and line patches.</summary>
public sealed record DiffFile(
    string Path,
    string? OldPath,
    DiffFileChangeStatus Status,
    string? OldMode,
    string? NewMode,
    bool IsBinary,
    bool IsEolOnly,
    bool IsEncodingOnly,
    bool IsLfsPointer,
    long? OldSize,
    long? NewSize,
    string RawHeader,
    DiffHunk[] Hunks)
{
    private const string GitlinkMode = "160000";

    public bool IsModeChanged => OldMode is not null && NewMode is not null && OldMode != NewMode;

    /// <summary>True for a submodule, whose path is a commit pointer and not a file that can be read or patched.</summary>
    public bool IsSubmodule => OldMode == GitlinkMode || NewMode == GitlinkMode;

    /// <summary>True when some line was not valid UTF-8 and shows replacement characters, so it must not be staged.</summary>
    public bool HasInvalidEncoding { get; init; }

    /// <summary>True when the file is under LFS but the real content could not be read, so no text diff exists.</summary>
    public bool IsLfsContentMissing { get; init; }
}
