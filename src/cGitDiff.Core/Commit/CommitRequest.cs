namespace cGitDiff.Core.Commit;

/// <summary>What to commit: the full message (summary, blank line, description) and the commit options; signing follows git's commit.gpgsign.</summary>
public sealed record CommitRequest(string Message, bool Amend, bool SignOff, bool NoVerify);
