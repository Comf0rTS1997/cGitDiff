using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Reads the small text files inside a git dir.</summary>
internal static class RepoFiles
{
    private const string HeadFile = "HEAD";
    private const string SymbolicRefPrefix = "ref: ";
    private const string LocalBranchPrefix = "refs/heads/";

    /// <summary>The branch name git writes into the HEAD file of a reftable repository, where the real HEAD lives in the ref tables.</summary>
    public const string ReftableStubBranch = ".invalid";

    public static async Task<string?> ReadTrimmedAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            string text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            return text.Trim();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public static async Task<int> ReadIntAsync(string path, CancellationToken cancellationToken)
    {
        string? text = await ReadTrimmedAsync(path, cancellationToken).ConfigureAwait(false);
        return int.TryParse(text, out int value) ? value : 0;
    }

    public static async Task<RepoHeadInfo> ReadHeadAsync(string gitDir, CancellationToken cancellationToken)
    {
        string? text = await ReadTrimmedAsync(Path.Combine(gitDir, HeadFile), cancellationToken).ConfigureAwait(false);

        if (text is null)
        {
            return new RepoHeadInfo(null, GitObjectId.Empty);
        }

        if (!text.StartsWith(SymbolicRefPrefix, StringComparison.Ordinal))
        {
            return new RepoHeadInfo(null, GitObjectId.TryParse(text, out GitObjectId id) ? id : GitObjectId.Empty);
        }

        string target = text[SymbolicRefPrefix.Length..];
        string name = target.StartsWith(LocalBranchPrefix, StringComparison.Ordinal) ? target[LocalBranchPrefix.Length..] : target;
        return new RepoHeadInfo(name, GitObjectId.Empty);
    }
}
