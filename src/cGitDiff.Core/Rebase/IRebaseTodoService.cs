namespace cGitDiff.Core.Rebase;

/// <summary>Parses and writes the todo file of an interactive rebase.</summary>
public interface IRebaseTodoService
{
    /// <summary>Reads the commit lines, and keeps every other command line as it is; comments and blank lines are dropped.</summary>
    IReadOnlyList<RebaseTodoLine> Parse(string todoText);

    /// <summary>As above, for a git that is set to comment with another prefix than the hash sign.</summary>
    IReadOnlyList<RebaseTodoLine> Parse(string todoText, string commentPrefix);

    string Serialize(IReadOnlyList<RebaseTodoLine> lines);

    /// <summary>Returns why git would refuse the list, or null when it is fine.</summary>
    string? Validate(IReadOnlyList<RebaseTodoLine> lines);
}
