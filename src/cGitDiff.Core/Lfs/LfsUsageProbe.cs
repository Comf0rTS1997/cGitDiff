using System.Collections.Concurrent;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Tells whether an attributes file of the repository sends any path through Git LFS, and keeps the answer until one of the files changes.</summary>
internal sealed class LfsUsageProbe
{
    private const string AttributesName = ".gitattributes";
    private const string InfoFolder = "info";
    private const string InfoAttributesName = "attributes";
    private const string IndexName = "index";
    private const string NestedPathspec = ":(glob)**/" + AttributesName;
    private const char Slash = '/';
    private const char Nul = '\0';

    private readonly IGitClientFactory clients;
    private readonly ConcurrentDictionary<string, Remembered> byWorktree = new(StringComparer.OrdinalIgnoreCase);

    public LfsUsageProbe(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    private readonly record struct FileStamp(DateTime WrittenUtc, long Length);

    private readonly record struct Stamp(FileStamp Root, FileStamp Info, FileStamp Index);

    private sealed record Remembered(Stamp Stamp, bool UsesLfs);

    /// <summary>False only when no attributes file in the worktree or in info/attributes names filter=lfs; files outside the repository are not read.</summary>
    public async Task<bool> UsesLfsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Stamp stamp = StampOf(repo);

        if (byWorktree.TryGetValue(repo.GitDir, out Remembered? known) && known.Stamp == stamp)
        {
            return known.UsesLfs;
        }

        bool uses = await ReadAsync(repo, cancellationToken).ConfigureAwait(false);
        byWorktree[repo.GitDir] = new Remembered(stamp, uses);
        return uses;
    }

    private static Stamp StampOf(RepoContext repo)
    {
        return new Stamp(
            StampOf(RootAttributesPath(repo)),
            StampOf(InfoAttributesPath(repo)),
            StampOf(Path.Combine(repo.GitDir, IndexName)));
    }

    private static FileStamp StampOf(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new FileStamp(info.LastWriteTimeUtc, info.Length) : default;
    }

    private static string RootAttributesPath(RepoContext repo)
    {
        return Path.Combine(repo.WorktreeRoot, AttributesName);
    }

    private static string InfoAttributesPath(RepoContext repo)
    {
        return Path.Combine(repo.CommonDir, InfoFolder, InfoAttributesName);
    }

    private static async Task<bool> NamesLfsAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        string content = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        return LfsPatternParser.Parse(path, content).Count > 0;
    }

    private async Task<bool> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        if (await NamesLfsAsync(RootAttributesPath(repo), cancellationToken).ConfigureAwait(false)
            || await NamesLfsAsync(InfoAttributesPath(repo), cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        GitRequest request = repo.ReadRequest("ls-files", "-z", "--cached", "--", NestedPathspec);
        GitResult listing = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);

        foreach (string file in listing.StdoutText.Split(Nul, StringSplitOptions.RemoveEmptyEntries))
        {
            string full = Path.Combine(repo.WorktreeRoot, file.Replace(Slash, Path.DirectorySeparatorChar));

            if (await NamesLfsAsync(full, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }
}
