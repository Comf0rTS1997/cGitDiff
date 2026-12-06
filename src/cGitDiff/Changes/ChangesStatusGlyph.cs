using cGitDiff.Core.Status;

namespace cGitDiff.Changes;

/// <summary>What kind of change a row shows, which picks its letter and colour.</summary>
public enum ChangesStatusKind
{
    Added,
    Modified,
    Deleted,
    Renamed,
    Copied,
    TypeChanged,
    Conflict,
    Untracked,
}

/// <summary>Maps the status code of the side a row is shown for to its kind and letter.</summary>
public static class ChangesStatusGlyph
{
    public static ChangesStatusKind KindOf(ChangesGroupKind group, StatusEntry entry)
    {
        if (group == ChangesGroupKind.Conflicts)
        {
            return ChangesStatusKind.Conflict;
        }

        if (entry.IsUntracked)
        {
            return ChangesStatusKind.Untracked;
        }

        StatusCode code = group == ChangesGroupKind.Staged ? entry.IndexStatus : entry.WorktreeStatus;
        return code switch
        {
            StatusCode.Added => ChangesStatusKind.Added,
            StatusCode.Deleted => ChangesStatusKind.Deleted,
            StatusCode.Renamed => ChangesStatusKind.Renamed,
            StatusCode.Copied => ChangesStatusKind.Copied,
            StatusCode.TypeChanged => ChangesStatusKind.TypeChanged,
            _ => ChangesStatusKind.Modified,
        };
    }

    public static string LetterOf(ChangesStatusKind kind)
    {
        return kind switch
        {
            ChangesStatusKind.Added => "A",
            ChangesStatusKind.Deleted => "D",
            ChangesStatusKind.Renamed => "R",
            ChangesStatusKind.Copied => "C",
            ChangesStatusKind.TypeChanged => "T",
            ChangesStatusKind.Conflict => "U",
            ChangesStatusKind.Untracked => "?",
            _ => "M",
        };
    }
}
