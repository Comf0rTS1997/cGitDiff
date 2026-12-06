using cGitDiff.Core.Status;

namespace cGitDiff.Core.Conflict;

/// <summary>Everything the conflict page needs for one file; a stage text is null when that side has no version, and for a submodule the stage texts are its commit ids.</summary>
public sealed record ConflictFileContent(
    string Path,
    StatusConflictKind Kind,
    bool IsBinary,
    bool IsSubmodule,
    string? BaseText,
    string? OursText,
    string? TheirsText,
    string? WorkingText,
    ConflictDocument? Document,
    string? DocumentError)
{
    private const int ShortIdLength = 7;

    public bool IsContentConflict => Kind is StatusConflictKind.BothModified or StatusConflictKind.BothAdded;

    public bool IsInConflict => Kind != StatusConflictKind.None;

    /// <summary>Why there is no text merge for this file, or null when there is one.</summary>
    public string? Notice => DocumentError ?? (IsSubmodule ? $"A submodule: ours is at {Short(OursText)}, theirs is at {Short(TheirsText)}." : null);

    private static string Short(string? id)
    {
        return id is null ? "nothing" : id.Length > ShortIdLength ? id[..ShortIdLength] : id;
    }
}
