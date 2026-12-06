namespace cGitDiff.Core.Conflict;

/// <summary>The index stages of one unmerged path with the object id of each, and whether the entries are submodule commits.</summary>
public sealed record ConflictStageInfo(ConflictStages Stages, string? BaseId, string? OursId, string? TheirsId, bool IsGitlink)
{
    public static ConflictStageInfo Empty { get; } = new(ConflictStages.None, null, null, null, false);

    public ConflictStageInfo With(int stage, string id, bool isGitlink)
    {
        return stage switch
        {
            ConflictStageParser.BaseStage => this with { Stages = Stages | ConflictStages.Base, BaseId = id, IsGitlink = IsGitlink || isGitlink },
            ConflictStageParser.OursStage => this with { Stages = Stages | ConflictStages.Ours, OursId = id, IsGitlink = IsGitlink || isGitlink },
            ConflictStageParser.TheirsStage => this with { Stages = Stages | ConflictStages.Theirs, TheirsId = id, IsGitlink = IsGitlink || isGitlink },
            _ => this,
        };
    }
}
