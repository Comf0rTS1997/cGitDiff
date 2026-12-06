namespace cGitDiff.Core.Undo;

/// <summary>What undoing the last operation would do, with the exact commands, so the user can read it before it runs.</summary>
public sealed record UndoPlan(UndoKind Kind, string Description, IReadOnlyList<UndoStep> Steps, bool DiscardsChanges);
