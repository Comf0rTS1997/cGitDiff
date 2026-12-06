namespace cGitDiff.Core.History;

/// <summary>Which commits a log query starts from.</summary>
public enum HistoryLogScope
{
    Head,
    AllRefs,
    Refs,
}
