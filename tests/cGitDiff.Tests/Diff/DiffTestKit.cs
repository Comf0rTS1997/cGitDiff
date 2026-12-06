using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Diff;

/// <summary>Builds the real diff service on the isolated git context and applies patches to temp repositories.</summary>
internal static class DiffTestKit
{
    public static DiffService CreateService()
    {
        return CreateService(GitTestContext.Shared);
    }

    public static DiffService CreateService(GitTestContext context)
    {
        var blobs = new DiffBlobReader(context.Clients);
        var contents = new DiffContentReader(blobs, context.Clients);
        return new DiffService(context.Clients, blobs, contents);
    }

    public static DiffContentReader CreateContentReader()
    {
        GitTestContext context = GitTestContext.Shared;
        return new DiffContentReader(new DiffBlobReader(context.Clients), context.Clients);
    }

    public static Task<RepoContext> OpenAsync(TempRepo repo)
    {
        return GitTestContext.Shared.OpenAsync(repo.Path);
    }

    public static byte[] Bytes(params string[] lines)
    {
        return Encoding.UTF8.GetBytes(Join(lines));
    }

    public static string Join(params string[] lines)
    {
        return string.Concat(lines.Select(line => line + "\n"));
    }

    public static GitResult Apply(TempRepo repo, string patch, params string[] options)
    {
        string[] args = ["apply", .. options];
        return repo.TryGitWithInput(repo.Path, Encoding.UTF8.GetBytes(patch), args);
    }

    public static HashSet<int> Select(params int[] indexes)
    {
        return [.. indexes];
    }
}
