using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

public sealed partial class DiffService
{
    /// <summary>An LFS side larger than this is never read into memory for a text diff; the view shows its size instead.</summary>
    public const long LfsDiffByteLimit = 8L * 1024 * 1024;

    private sealed record LfsSide(string Revision, string Path, byte[]? Stored, long? Size)
    {
        public bool IsOnDisk => Revision == DiffRevisions.WorkingTree;

        public bool IsPointer => Stored is not null && DiffLfsPointers.IsPointer(Stored);
    }

    // The repository holds pointer text, so the real content of both sides is diffed here, unless a side is too big to hold in memory.
    private async Task<DiffFile> ReadLfsDiffAsync(RepoContext repo, DiffTarget target, DiffFile pointerDiff, DiffOptions options, CancellationToken cancellationToken)
    {
        LfsSide? oldSide = pointerDiff.Status == DiffFileChangeStatus.Added ? null : await DescribeLfsSideAsync(repo, target, DiffSide.Old, pointerDiff.OldPath ?? pointerDiff.Path, cancellationToken).ConfigureAwait(false);
        LfsSide? newSide = pointerDiff.Status == DiffFileChangeStatus.Deleted ? null : await DescribeLfsSideAsync(repo, target, DiffSide.New, pointerDiff.Path, cancellationToken).ConfigureAwait(false);
        DiffFile lfs = pointerDiff with { IsLfsPointer = true, OldSize = oldSide?.Size, NewSize = newSide?.Size, Hunks = [] };

        if ((oldSide?.Size ?? 0) > LfsDiffByteLimit || (newSide?.Size ?? 0) > LfsDiffByteLimit)
        {
            return lfs with { IsBinary = true };
        }

        byte[]? oldContent = await ReadLfsContentAsync(repo, oldSide, cancellationToken).ConfigureAwait(false);
        byte[]? newContent = await ReadLfsContentAsync(repo, newSide, cancellationToken).ConfigureAwait(false);

        if ((oldSide is not null && IsUnavailable(oldContent)) || (newSide is not null && IsUnavailable(newContent)))
        {
            return lfs with { IsLfsContentMissing = true };
        }

        return DiffLfsContents(lfs, oldContent, newContent, options);
    }

    private static DiffFile DiffLfsContents(DiffFile lfs, byte[]? oldContent, byte[]? newContent, DiffOptions options)
    {
        if ((oldContent is not null && DiffTextLines.LooksBinary(oldContent)) || (newContent is not null && DiffTextLines.LooksBinary(newContent)))
        {
            return lfs with { IsBinary = true };
        }

        DiffTextLines oldText = DiffTextLines.Split(oldContent ?? []);
        DiffTextLines newText = DiffTextLines.Split(newContent ?? []);
        return lfs with
        {
            Hunks = DiffLineDiffer.Diff(oldText, newText, options),
            HasInvalidEncoding = oldText.HasInvalidEncoding || newText.HasInvalidEncoding,
        };
    }

    // The stored pointer is tiny, so the size, and the decision to read the object at all, come before any big read.
    private async Task<LfsSide> DescribeLfsSideAsync(RepoContext repo, DiffTarget target, DiffSide side, string path, CancellationToken cancellationToken)
    {
        string rev = await contents.ResolveRevisionAsync(repo, target, side, cancellationToken).ConfigureAwait(false);

        if (rev == DiffRevisions.WorkingTree)
        {
            return new LfsSide(rev, path, null, DiffBlobReader.ReadDiskSize(repo, path));
        }

        byte[] stored = await blobs.ReadStoredAsync(repo, rev, path, cancellationToken).ConfigureAwait(false);
        long? size = DiffLfsPointers.IsPointer(stored) ? DiffLfsPointers.TryReadSize(stored) : stored.Length;
        return new LfsSide(rev, path, stored, size);
    }

    // Null stands for a side that does not exist, or whose LFS object git could not produce; the caller tells them apart by the side.
    private async Task<byte[]?> ReadLfsContentAsync(RepoContext repo, LfsSide? side, CancellationToken cancellationToken)
    {
        if (side is null)
        {
            return null;
        }

        if (side.IsOnDisk)
        {
            return await blobs.ReadAsync(repo, side.Revision, side.Path, cancellationToken).ConfigureAwait(false);
        }

        if (!side.IsPointer)
        {
            return side.Stored;
        }

        try
        {
            return await blobs.ReadFilteredAsync(repo, side.Revision, side.Path, cancellationToken).ConfigureAwait(false);
        }
        catch (GitError)
        {
            return null;
        }
    }

    private static bool IsUnavailable(byte[]? content)
    {
        return content is null || DiffLfsPointers.IsPointer(content);
    }
}
