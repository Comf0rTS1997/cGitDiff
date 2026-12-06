using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;

namespace cGitDiff.Core.FileHistory;

/// <summary>Reads the NUL-separated tokens of `git log --follow --name-status -z` and keeps track of the file's path as it walks back through renames.</summary>
internal sealed class FileHistoryParser
{
    /// <summary>Starts the token of a commit; no path or status can begin with it.</summary>
    internal const byte RecordStart = 0x1E;

    private const char LineFeed = '\n';
    private const char RenameLetter = 'R';
    private const char CopyLetter = 'C';
    private const int SinglePathCount = 1;
    private const int RenamePathCount = 2;

    private readonly HistoryLogParser headers;
    private HistoryCommitHeader? header;
    private string currentPath;
    private DiffFileChangeStatus status;
    private bool hasStatus;
    private bool skipRest;
    private int pathsLeft;
    private string? newPath;
    private string? oldPath;

    public FileHistoryParser(HistoryLogParser headers, string startPath)
    {
        this.headers = headers;
        currentPath = startPath;
    }

    /// <summary>Feeds one token; returns the previous commit's entry when the token starts the next commit.</summary>
    public FileHistoryEntry? Push(ReadOnlySpan<byte> token)
    {
        if (token.IsEmpty)
        {
            return null;
        }

        if (token[0] == RecordStart)
        {
            FileHistoryEntry? finished = Complete();
            Begin(token[1..]);
            return finished;
        }

        if (header is not null)
        {
            ReadNameStatus(token);
        }

        return null;
    }

    /// <summary>Returns the entry of the last commit once the stream ended.</summary>
    public FileHistoryEntry? Finish()
    {
        return Complete();
    }

    private static DiffFileChangeStatus StatusOf(char letter)
    {
        return letter switch
        {
            'A' => DiffFileChangeStatus.Added,
            'D' => DiffFileChangeStatus.Deleted,
            RenameLetter => DiffFileChangeStatus.Renamed,
            CopyLetter => DiffFileChangeStatus.Copied,
            'T' => DiffFileChangeStatus.TypeChanged,
            'U' => DiffFileChangeStatus.Unmerged,
            _ => DiffFileChangeStatus.Modified,
        };
    }

    private void Begin(ReadOnlySpan<byte> headerText)
    {
        header = headers.TryParse(headerText);
        status = DiffFileChangeStatus.Modified;
        hasStatus = false;
        skipRest = false;
        pathsLeft = 0;
        newPath = null;
        oldPath = null;
    }

    private void ReadNameStatus(ReadOnlySpan<byte> token)
    {
        string text = Encoding.UTF8.GetString(token).Trim(LineFeed);

        if (text.Length == 0)
        {
            return;
        }

        if (pathsLeft == 0)
        {
            StartStatus(text[0]);
            return;
        }

        pathsLeft--;

        if (skipRest)
        {
            return;
        }

        if (status is DiffFileChangeStatus.Renamed or DiffFileChangeStatus.Copied && pathsLeft == RenamePathCount - 1)
        {
            oldPath = text;
        }
        else
        {
            newPath = text;
        }
    }

    private void StartStatus(char letter)
    {
        // A path filter on a directory lists several files per commit; the first one is the entry and the rest are skipped.
        skipRest = hasStatus;
        hasStatus = true;
        status = skipRest ? status : StatusOf(letter);
        pathsLeft = letter is RenameLetter or CopyLetter ? RenamePathCount : SinglePathCount;
    }

    private FileHistoryEntry? Complete()
    {
        if (header is null)
        {
            return null;
        }

        string path = newPath ?? currentPath;
        var entry = new FileHistoryEntry(header, path, oldPath, status);
        currentPath = oldPath ?? path;
        header = null;
        return entry;
    }
}
