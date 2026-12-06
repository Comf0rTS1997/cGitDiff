namespace cGitDiff.Core.Rebase;

/// <summary>What the rebase does with one commit of the todo list.</summary>
public enum RebaseTodoAction
{
    Pick,
    Reword,
    Edit,
    Squash,
    Fixup,
    Drop,
}

/// <summary>One line of the rebase todo list that the editor handles as a unit.</summary>
public abstract record RebaseTodoLine;

/// <summary>A commit line; NewMessage is the replacement text of a reword, or null to keep the message.</summary>
public sealed record RebaseTodoCommit(RebaseTodoAction Action, string CommitId, string Subject) : RebaseTodoLine
{
    /// <summary>The option git put after the command, such as -C of a fixup.</summary>
    public string? Option { get; init; }

    public string? NewMessage { get; init; }
}

/// <summary>A line the editor does not edit, such as exec, break, label or merge, kept exactly as git wrote it.</summary>
public sealed record RebaseTodoPassthrough(string Text) : RebaseTodoLine;
