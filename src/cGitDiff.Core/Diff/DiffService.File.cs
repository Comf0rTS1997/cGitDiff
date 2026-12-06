using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

public sealed partial class DiffService
{
    private const int NoIndexDifferenceExitCode = 1;

    public Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken)
    {
        return GetFileDiffAsync(repo, target, path, null, options, cancellationToken);
    }

    public async Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, string? oldPath, DiffOptions options, CancellationToken cancellationToken)
    {
        DiffTarget sides = await DiffStashTargets.ForPathAsync(clients, repo, target, path, cancellationToken).ConfigureAwait(false);
        string[] paths = oldPath is null || oldPath == path ? [path] : [oldPath, path];
        GitResult result = await RunTargetAsync(repo, sides, targetArguments => DiffArguments.ForFileDiff(targetArguments, options, paths), cancellationToken).ConfigureAwait(false);
        DiffFile? diff = PickFile(DiffGitParser.Parse(result.Stdout.Span), path);
        diff ??= await TryReadUntrackedAsync(repo, sides, path, options, cancellationToken).ConfigureAwait(false);
        diff ??= EmptyDiff(path);
        return await CompleteAsync(repo, sides, diff, options, cancellationToken).ConfigureAwait(false);
    }

    private static DiffFile? PickFile(IReadOnlyList<DiffFile> files, string path)
    {
        DiffFile? typeChange = DiffTypeChange.TryMerge(files, path);

        if (typeChange is not null)
        {
            return typeChange;
        }

        foreach (DiffFile file in files)
        {
            if (string.Equals(file.Path, path, StringComparison.Ordinal))
            {
                return file;
            }
        }

        return files.Count == 1 ? files[0] : null;
    }

    private static DiffFile EmptyDiff(string path)
    {
        return new DiffFile(path, null, DiffFileChangeStatus.Modified, null, null, false, false, false, false, null, null, string.Empty, []);
    }

    private async Task<DiffFile?> TryReadUntrackedAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken)
    {
        if (target is not DiffTarget.WorkingTreeVsIndex || !await IsUntrackedAsync(repo, path, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        GitRequest request = repo.ReadRequest(DiffArguments.ForUntrackedFile(options, path)) with { AcceptedExitCodes = [NoIndexDifferenceExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        DiffFile? diff = PickFile(DiffGitParser.Parse(result.Stdout.Span), path);
        return diff ?? EmptyDiff(path) with { Status = DiffFileChangeStatus.Added, NewMode = "100644" };
    }

    private async Task<bool> IsUntrackedAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("ls-files", "-z", "--others", "--exclude-standard", "--", path);
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.StdoutText.Split('\0', StringSplitOptions.RemoveEmptyEntries).Contains(path, StringComparer.Ordinal);
    }

    private async Task<DiffFile> CompleteAsync(RepoContext repo, DiffTarget target, DiffFile diff, DiffOptions options, CancellationToken cancellationToken)
    {
        if (DiffLfsPointers.IsLfsDiff(diff))
        {
            return await ReadLfsDiffAsync(repo, target, diff, options, cancellationToken).ConfigureAwait(false);
        }

        return diff.IsBinary ? await AttachFileSizesAsync(repo, target, diff, cancellationToken).ConfigureAwait(false) : diff;
    }

    private async Task<DiffFile> AttachFileSizesAsync(RepoContext repo, DiffTarget target, DiffFile diff, CancellationToken cancellationToken)
    {
        long? oldSize = diff.Status == DiffFileChangeStatus.Added ? null : await ReadSideSizeAsync(repo, target, DiffSide.Old, diff.OldPath ?? diff.Path, cancellationToken).ConfigureAwait(false);
        long? newSize = diff.Status == DiffFileChangeStatus.Deleted ? null : await ReadSideSizeAsync(repo, target, DiffSide.New, diff.Path, cancellationToken).ConfigureAwait(false);
        return diff with { OldSize = oldSize, NewSize = newSize };
    }

    private async Task<long?> ReadSideSizeAsync(RepoContext repo, DiffTarget target, DiffSide side, string path, CancellationToken cancellationToken)
    {
        string rev = await contents.ResolveRevisionAsync(repo, target, side, cancellationToken).ConfigureAwait(false);

        if (rev == DiffRevisions.WorkingTree)
        {
            return DiffBlobReader.ReadDiskSize(repo, path);
        }

        string spec = rev.Length == 0 ? $":{path}" : $"{rev}:{path}";
        long?[] sizes = await blobs.ReadObjectSizesAsync(repo, [spec], cancellationToken).ConfigureAwait(false);
        return sizes[0];
    }
}
