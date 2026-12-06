using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Blame;

/// <summary>Turns a blame request into the git argument list; the revision is resolved by the caller so it can never be read as an option.</summary>
internal static class BlameArguments
{
    private const string IgnoreRevsFileName = ".git-blame-ignore-revs";

    public static IReadOnlyList<string> Build(RepoContext repo, BlameRequest request, GitObjectId? revision)
    {
        var args = new List<string> { "-c", "core.quotePath=false", "blame", "--porcelain", "--incremental" };

        if (request.Options.IgnoreWhitespace)
        {
            args.Add("-w");
        }

        if (request.Options.DetectMoves)
        {
            args.Add("-M");
            args.Add("-C");
        }

        if (request.Options.HonorIgnoreRevsFile && HasIgnoreRevsFile(repo))
        {
            args.Add("--ignore-revs-file");
            args.Add(IgnoreRevsFileName);
        }

        if (revision is { } id)
        {
            args.Add(id.ToString());
        }

        args.Add("--");
        args.Add(request.Path);
        return args;
    }

    private static bool HasIgnoreRevsFile(RepoContext repo)
    {
        return File.Exists(Path.Combine(repo.WorktreeRoot, IgnoreRevsFileName));
    }
}
