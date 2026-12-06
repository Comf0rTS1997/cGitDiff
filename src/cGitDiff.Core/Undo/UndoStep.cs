namespace cGitDiff.Core.Undo;

/// <summary>One git command an undo will run.</summary>
public sealed record UndoStep(IReadOnlyList<string> Args)
{
    public string CommandLine => "git " + string.Join(' ', Args);
}
