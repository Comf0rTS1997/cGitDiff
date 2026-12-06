using cGitDiff.Core.Diff;

namespace cGitDiff.Core.Stash;

/// <summary>Parses `git stash show --name-status -z` output into file changes.</summary>
internal static class StashFileParser
{
    private const char Separator = '\0';
    private const char RenameLetter = 'R';
    private const char CopyLetter = 'C';

    public static IReadOnlyList<DiffFileChange> Parse(string output)
    {
        string[] tokens = output.Split(Separator, StringSplitOptions.RemoveEmptyEntries);
        var files = new List<DiffFileChange>();
        int position = 0;

        while (position < tokens.Length)
        {
            string status = tokens[position++];
            bool hasTwoPaths = status[0] is RenameLetter or CopyLetter;

            if (position + (hasTwoPaths ? 1 : 0) >= tokens.Length)
            {
                throw new InvalidDataException($"The stash file list ends in the middle of the '{status}' entry.");
            }

            string first = tokens[position++];
            string? second = hasTwoPaths ? tokens[position++] : null;
            files.Add(new DiffFileChange(second ?? first, second is null ? null : first, StatusOf(status[0]), false, null, null, null, null));
        }

        return files;
    }

    private static DiffFileChangeStatus StatusOf(char letter)
    {
        return letter switch
        {
            'M' => DiffFileChangeStatus.Modified,
            'A' => DiffFileChangeStatus.Added,
            'D' => DiffFileChangeStatus.Deleted,
            RenameLetter => DiffFileChangeStatus.Renamed,
            CopyLetter => DiffFileChangeStatus.Copied,
            'T' => DiffFileChangeStatus.TypeChanged,
            'U' => DiffFileChangeStatus.Unmerged,
            _ => throw new InvalidDataException($"Unknown file status '{letter}' in a stash file list."),
        };
    }
}
