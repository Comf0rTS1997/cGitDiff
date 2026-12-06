namespace cGitDiff.Core.Undo;

/// <summary>What a reflog subject says happened, and how far back a reset must go to undo it; a null ResetSwitch means decide from the working tree.</summary>
internal sealed record UndoClassification(UndoKind Kind, string? ResetSwitch);
