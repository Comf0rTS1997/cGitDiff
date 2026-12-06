using cGitDiff.Core.Git;

namespace cGitDiff.History;

/// <summary>A parent commit shown as a clickable short id in the details meta line.</summary>
public sealed record HistoryParentLink(GitObjectId Id)
{
    public const int ShortLength = 7;

    public string ShortSha => Id.ToShortString(ShortLength);
}
