namespace cGitDiff.Core.Diff;

/// <summary>Git prints a change of file type, such as a file that became a symlink or a submodule, as a deletion and an addition of the same path; this shows them as one change.</summary>
public static class DiffTypeChange
{
    /// <summary>One TypeChanged diff made of the deletion and the addition of the path, or null when the path has no such pair.</summary>
    public static DiffFile? TryMerge(IReadOnlyList<DiffFile> files, string path)
    {
        DiffFile? deleted = files.FirstOrDefault(file => file.Status == DiffFileChangeStatus.Deleted && file.Path == path);
        DiffFile? added = files.FirstOrDefault(file => file.Status == DiffFileChangeStatus.Added && file.Path == path);

        if (deleted is null || added is null)
        {
            return null;
        }

        return new DiffFile(
            path,
            null,
            DiffFileChangeStatus.TypeChanged,
            deleted.OldMode,
            added.NewMode,
            deleted.IsBinary || added.IsBinary,
            false,
            false,
            false,
            null,
            null,
            deleted.RawHeader + added.RawHeader,
            [.. deleted.Hunks, .. added.Hunks])
        {
            HasInvalidEncoding = deleted.HasInvalidEncoding || added.HasInvalidEncoding,
        };
    }
}
