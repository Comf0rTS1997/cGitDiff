using cGitDiff.Core.History;

namespace cGitDiff.Core.Bisect;

/// <summary>What a bisect between two commits would test, for the question asked before it starts.</summary>
public sealed record BisectPlan(HistoryCommitHeader Good, HistoryCommitHeader Bad, int InBetween, int Steps);
