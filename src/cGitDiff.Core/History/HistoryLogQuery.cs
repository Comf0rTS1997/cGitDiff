namespace cGitDiff.Core.History;

/// <summary>A log request whose filters git applies itself; a MaxCount of 0 means no limit.</summary>
public sealed record HistoryLogQuery
{
    public HistoryLogScope Scope { get; init; } = HistoryLogScope.Head;

    /// <summary>The starting points for Scope Refs; for AllRefs they are added on top of every ref.</summary>
    public IReadOnlyList<string> Refs { get; init; } = [];

    public string? Path { get; init; }

    public bool FollowRenames { get; init; }

    public string? Grep { get; init; }

    public string? Author { get; init; }

    public string? PickaxeText { get; init; }

    public DateTimeOffset? Since { get; init; }

    public int Skip { get; init; }

    public int MaxCount { get; init; }

    /// <summary>Adds the stash ref and its commits to an AllRefs query.</summary>
    public bool IncludeStashes { get; init; }

    /// <summary>Hides everything an existing ref reaches, so Refs holding reflog-only commits stream just those.</summary>
    public bool ExcludeAllRefs { get; init; }

    /// <summary>True when git narrows the commit set, so parent links are incomplete and no lane graph applies.</summary>
    public bool IsFiltered => Grep is not null || Author is not null || PickaxeText is not null || Path is not null || Since is not null;
}
