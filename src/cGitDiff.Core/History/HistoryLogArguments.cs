using System.Globalization;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>Turns a log query into the git argument list; filters are always passed to git, never applied in memory.</summary>
internal static class HistoryLogArguments
{
    private const string SinceFormat = "yyyy-MM-ddTHH:mm:ssK";

    // An unborn HEAD is skipped instead of failing the whole log, as after a switch to an orphan branch.
    private const string IgnoreMissing = "--ignore-missing";

    // The bracket stops git from appending /* to a pattern, so only the stash ref itself matches.
    private const string StashGlob = "--glob=refs/stas[h]";

    public static IReadOnlyList<string> Build(HistoryLogQuery query, IReadOnlyList<GitObjectId> detachedWorktreeHeads)
    {
        var args = new List<string> { "log", "--no-color", "--no-show-signature", "--decorate=no", "-z", HistoryLogFormat.FormatArgument };
        AddOrdering(args, query);
        AddFilters(args, query);
        AddRevisions(args, query, detachedWorktreeHeads);
        args.Add("--");

        if (query.Path is not null)
        {
            args.Add(query.Path);
        }

        return args;
    }

    private static void AddOrdering(List<string> args, HistoryLogQuery query)
    {
        if (!query.IsFiltered)
        {
            args.Add("--topo-order");
        }

        if (query.Skip > 0)
        {
            args.Add("--skip=" + query.Skip.ToString(CultureInfo.InvariantCulture));
        }

        if (query.MaxCount > 0)
        {
            args.Add("--max-count=" + query.MaxCount.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void AddFilters(List<string> args, HistoryLogQuery query)
    {
        if (query.Grep is not null || query.Author is not null)
        {
            args.Add("--regexp-ignore-case");
            args.Add("--fixed-strings");
        }

        if (query.Grep is not null)
        {
            args.Add("--grep=" + query.Grep);
        }

        if (query.Author is not null)
        {
            args.Add("--author=" + query.Author);
        }

        if (query.PickaxeText is not null)
        {
            args.Add("-S" + query.PickaxeText);
        }

        if (query.Since is { } since)
        {
            args.Add("--since=" + since.ToString(SinceFormat, CultureInfo.InvariantCulture));
        }

        if (query.FollowRenames && query.Path is not null)
        {
            args.Add("--follow");
        }
    }

    private static void AddRevisions(List<string> args, HistoryLogQuery query, IReadOnlyList<GitObjectId> detachedWorktreeHeads)
    {
        switch (query.Scope)
        {
            case HistoryLogScope.Head:
                args.Add(IgnoreMissing);
                args.Add("HEAD");
                break;
            case HistoryLogScope.AllRefs:
                args.Add(IgnoreMissing);
                AddAllRefs(args, query, detachedWorktreeHeads);
                break;
            case HistoryLogScope.Refs:
                AddExplicitRefs(args, query);
                break;
        }

        if (query.ExcludeAllRefs)
        {
            args.Add("--not");
            args.Add("--all");
        }
    }

    private static void AddAllRefs(List<string> args, HistoryLogQuery query, IReadOnlyList<GitObjectId> detachedWorktreeHeads)
    {
        args.Add("--branches");
        args.Add("--remotes");
        args.Add("--tags");
        args.Add("HEAD");

        if (query.IncludeStashes)
        {
            args.Add(StashGlob);
        }

        foreach (GitObjectId head in detachedWorktreeHeads)
        {
            args.Add(head.ToString());
        }

        args.AddRange(query.Refs);
    }

    private static void AddExplicitRefs(List<string> args, HistoryLogQuery query)
    {
        if (query.Refs.Count == 0)
        {
            throw new ArgumentException("A query with scope Refs needs at least one ref.", nameof(query));
        }

        args.AddRange(query.Refs);
    }
}
