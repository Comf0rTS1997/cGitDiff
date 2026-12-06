using System.Globalization;
using System.Text;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

/// <summary>Reads file contents and object sizes, from git or straight from disk.</summary>
public sealed class DiffBlobReader
{
    private readonly IGitClientFactory clients;

    public DiffBlobReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    /// <summary>The file at a revision as the repository stores it, with an LFS pointer replaced by the real content; other filters such as text encodings are not applied, so the lines match what git diff shows.</summary>
    public async Task<byte[]> ReadAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        if (rev == DiffRevisions.WorkingTree)
        {
            return await File.ReadAllBytesAsync(Path.Combine(repo.WorktreeRoot, path), cancellationToken).ConfigureAwait(false);
        }

        byte[] stored = await ReadStoredAsync(repo, rev, path, cancellationToken).ConfigureAwait(false);
        return DiffLfsPointers.IsPointer(stored) ? await ReadFilteredAsync(repo, rev, path, cancellationToken).ConfigureAwait(false) : stored;
    }

    /// <summary>The bytes the repository stores for the file, which for an LFS file is the small pointer text.</summary>
    public async Task<byte[]> ReadStoredAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("cat-file", "blob", SpecOf(rev, path));
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.Stdout.ToArray();
    }

    /// <summary>The file with git's smudge filters applied, which turns an LFS pointer into the real content.</summary>
    public async Task<byte[]> ReadFilteredAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("cat-file", "--filters", SpecOf(rev, path));
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.Stdout.ToArray();
    }

    /// <summary>The raw object size of each spec such as a blob id or `rev:path`, in one process; null for a spec that does not exist.</summary>
    public async Task<long?[]> ReadObjectSizesAsync(RepoContext repo, IReadOnlyList<string> specs, CancellationToken cancellationToken)
    {
        if (specs.Count == 0)
        {
            return [];
        }

        byte[] stdin = Encoding.UTF8.GetBytes(string.Join('\n', specs) + '\n');
        GitRequest request = repo.ReadRequest("cat-file", "--batch-check=%(objectsize)") with { Stdin = stdin };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string[] lines = result.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var sizes = new long?[specs.Count];

        for (int i = 0; i < sizes.Length && i < lines.Length; i++)
        {
            sizes[i] = long.TryParse(lines[i], NumberStyles.None, CultureInfo.InvariantCulture, out long size) ? size : null;
        }

        return sizes;
    }

    /// <summary>The size of a file on disk, or null when it does not exist.</summary>
    public static long? ReadDiskSize(RepoContext repo, string path)
    {
        var info = new FileInfo(Path.Combine(repo.WorktreeRoot, path));
        return info.Exists ? info.Length : null;
    }

    private static string SpecOf(string rev, string path)
    {
        return $"{rev}:{path}";
    }
}
