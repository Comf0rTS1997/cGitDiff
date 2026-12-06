using cGitDiff.Core.Git;

namespace cGitDiff.History;

public sealed partial class HistoryViewModel
{
    private string? extraTipWorktree;
    private GitObjectId extraTip;

    /// <summary>Loads every ref plus this commit as one more starting point and selects it; for a commit no ref reaches any more.</summary>
    public async Task<bool> GoToUnreachableCommitAsync(GitObjectId id)
    {
        Scope = HistoryScopeKind.AllRefs;
        extraTipWorktree = workspace.WorktreeKey;
        extraTip = id;
        await ReloadAsync();
        return await GoToCommitAsync(id);
    }

    private IReadOnlyList<string> ExtraTipRefs()
    {
        bool applies = !extraTip.IsEmpty && extraTipWorktree == workspace.WorktreeKey;
        return applies ? [extraTip.ToString()] : [];
    }

    private void DropExtraTip()
    {
        extraTip = default;
        extraTipWorktree = null;
    }
}
