namespace cGitDiff.Core.History;

/// <summary>The signature state git reports with `%G?`.</summary>
public enum HistoryCommitSignature
{
    None,
    Good,
    Bad,
    GoodUnknownValidity,
    GoodExpired,
    GoodExpiredKey,
    GoodRevokedKey,
    CannotCheck,
}
