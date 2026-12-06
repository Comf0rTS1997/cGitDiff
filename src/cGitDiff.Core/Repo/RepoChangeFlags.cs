namespace cGitDiff.Core.Repo;

/// <summary>Which part of a repository changed on disk.</summary>
[Flags]
public enum RepoChangeFlags
{
    None = 0,
    WorkingTree = 1,
    Index = 2,
    Refs = 4,
    State = 8,
    Config = 16,
    All = WorkingTree | Index | Refs | State | Config,
}
