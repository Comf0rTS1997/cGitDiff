using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Finds every .gitattributes file of a worktree with one ls-files call and reads the LFS patterns out of them.</summary>
internal sealed class LfsAttributesReader
{
    private const string AttributesName = ".gitattributes";
    private const string AttributesPathspec = ":(glob)**/" + AttributesName;
    private const char Slash = '/';
    private const char Nul = '\0';

    private readonly IGitClientFactory clients;

    public LfsAttributesReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<IReadOnlyList<LfsPattern>> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", AttributesPathspec);
        GitResult listing = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string[] files = listing.StdoutText.Split(Nul, StringSplitOptions.RemoveEmptyEntries);
        var patterns = new List<LfsPattern>();

        foreach (string file in files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            string full = Path.Combine(repo.WorktreeRoot, file.Replace(Slash, Path.DirectorySeparatorChar));

            if (File.Exists(full))
            {
                string content = await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false);
                patterns.AddRange(LfsPatternParser.Parse(file, content));
            }
        }

        return patterns;
    }
}
