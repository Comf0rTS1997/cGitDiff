using System.IO;

namespace cGitDiff.Changes;

/// <summary>Size and last write time of a path, enough to tell whether an event on the worktree touched the file whose diff is shown.</summary>
public readonly record struct ChangesFileStamp(bool Exists, long Length, DateTime LastWriteUtc)
{
    private const char FolderMark = '/';

    /// <summary>Null when the path cannot be read, which callers treat as "changed".</summary>
    public static ChangesFileStamp? Of(string worktreeRoot, string path)
    {
        string full = Path.Combine(worktreeRoot, path.TrimEnd(FolderMark));

        try
        {
            FileSystemInfo info = path.EndsWith(FolderMark) ? new DirectoryInfo(full) : new FileInfo(full);
            long length = info is FileInfo file && file.Exists ? file.Length : 0;
            return new ChangesFileStamp(info.Exists, length, info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
