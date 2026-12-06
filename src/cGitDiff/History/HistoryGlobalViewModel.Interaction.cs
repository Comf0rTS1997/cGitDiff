using System.Collections.Immutable;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Stash;
using cGitDiff.Workspace;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalViewModel
{
    private const string LostNote = "Not on any branch, tag or HEAD. The reflog keeps it until git gc. Right-click and create a branch here to keep it.";
    private const string UncommittedNote = "Click to open Changes";
    private const string UncommittedTitle = "Uncommitted changes";
    private const string RefSeparator = " · ";
    private const int ShortLength = 7;

    private GitObjectId selectedId;
    private int tooltipRow = NoRow;

    /// <summary>What is under a screen point of the canvas: a node, a pill or nothing.</summary>
    public HistoryGlobalHit HitTest(double screenX, double screenY)
    {
        if (layout is null)
        {
            return HistoryGlobalHit.None;
        }

        bool labelsVisible = HistoryGlobalLod.For(Camera.Zoom).ShowsLabels;
        double slack = HistoryGlobalMetrics.HitRadiusSlack / Camera.Zoom;
        return reveal is { } shown
            ? layout.HitTest(Camera.WorldX(screenX), Camera.WorldY(screenY), slack, labelsVisible, HistoryGlobalRevealFilter.Of(shown))
            : layout.HitTest(Camera.WorldX(screenX), Camera.WorldY(screenY), slack, labelsVisible);
    }

    /// <summary>A click selects and opens the details; Ctrl+click compares with the selection; the uncommitted node opens Changes and a stash opens its contents.</summary>
    public void Click(HistoryGlobalHit hit, bool compare)
    {
        if (IsReplaying || hit.Kind == HistoryGlobalHitKind.None || layout is null)
        {
            return;
        }

        HistoryGlobalNodeInfo? info = layout.Describe(hit.Row);

        if (info is null)
        {
            return;
        }

        switch (info.Class)
        {
            case HistoryGlobalNodeClass.Uncommitted:
                _ = navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
                return;
            case HistoryGlobalNodeClass.Stash:
                SelectRowOnly(hit.Row);
                _ = GuardAsync(() => ShowStashAsync(info), "Could not show the stash");
                return;
        }

        if (compare && selectedRow >= 0 && hit.Row != selectedRow)
        {
            Compare(hit.Row);
            return;
        }

        Select(hit.Row);
    }

    /// <summary>A double click opens the commit in the Graph view.</summary>
    public void DoubleClick(HistoryGlobalHit hit)
    {
        if (IsReplaying || hit.Kind != HistoryGlobalHitKind.Node || layout?.Describe(hit.Row) is not { Class: not (HistoryGlobalNodeClass.Uncommitted or HistoryGlobalNodeClass.Stash) } info)
        {
            return;
        }

        _ = GuardAsync(() => OpenInGraphAsync(info), "Could not open the commit in the graph");
    }

    /// <summary>Selects a row and opens its commit in the details pane.</summary>
    public void Select(int row)
    {
        if (IsReplaying || layout is null || workspace.Repo is not { } repo || layout.Describe(row) is not { } info)
        {
            return;
        }

        SelectRowOnly(row);
        host.IsDetailsOpen = true;
        _ = host.Details.ShowCommitAsync(repo, info.Id);
    }

    /// <summary>Selects the next node in a direction, as the arrow keys do, and keeps it on screen.</summary>
    public void MoveSelection(HistoryGlobalDirection direction)
    {
        if (IsReplaying || layout is null)
        {
            return;
        }

        int from = selectedRow >= 0 ? selectedRow : layout.HeadRow;
        int next = from < 0 ? 0 : layout.FindNeighbor(from, direction);

        if (next >= 0)
        {
            FocusRow(next);
        }
    }

    /// <summary>Selects a row and brings it to the middle of the window.</summary>
    public void FocusRow(int row)
    {
        if (IsReplaying || layout is null)
        {
            return;
        }

        if (layout.Describe(row) is { Class: not (HistoryGlobalNodeClass.Uncommitted or HistoryGlobalNodeClass.Stash) })
        {
            Select(row);
        }
        else
        {
            SelectRowOnly(row);
        }

        if (layout.TryGetPosition(row, out double x, out double y))
        {
            Camera.CenterOn(x, y);
        }
    }

    /// <summary>Shows the tooltip of the hovered node, anchored to the node; the same node keeps its tooltip while the pointer moves over it.</summary>
    public void ShowTooltip(HistoryGlobalHit hit)
    {
        if (Replay.IsPlaying)
        {
            return;
        }

        replayTooltipRow = NoRow;
        AnchorTooltip(hit.Row);

        if (hit.Row == tooltipRow && Tooltip is not null)
        {
            return;
        }

        tooltipRow = hit.Row;
        Tooltip = hit.Kind == HistoryGlobalHitKind.Node && layout is not null ? BuildTooltip(layout, hit.Row) : null;
    }

    private void AnchorTooltip(int row)
    {
        if (layout is null || !layout.TryGetPosition(row, out double worldX, out double worldY))
        {
            return;
        }

        double radius = HistoryGlobalLod.For(Camera.Zoom).NodeRadius * Camera.Zoom;
        double screenY = Camera.ScreenY(worldY);
        TooltipBottom = screenY + radius;
        TooltipX = Camera.ScreenX(worldX);
        TooltipY = screenY - radius;
    }

    public void HideTooltip()
    {
        if (Replay.IsPlaying)
        {
            return;
        }

        replayTooltipRow = NoRow;
        tooltipRow = NoRow;
        Tooltip = null;
    }

    /// <summary>The context menu of what is under the pointer; the label of a stash opens the stash menu, and the uncommitted node has none.</summary>
    public IReadOnlyList<MenuItemModel> BuildMenu(HistoryGlobalHit hit)
    {
        if (IsReplaying || layout is null || workspace.Repo is not { } repo || hit.Kind == HistoryGlobalHitKind.None)
        {
            return [];
        }

        if (hit.Kind == HistoryGlobalHitKind.Pill && hit.Pill is not { Kind: HistoryGlobalPillKind.Stash })
        {
            return BuildPillMenu(repo, hit);
        }

        HistoryGlobalNodeInfo? info = layout.Describe(hit.Row);

        return info switch
        {
            null => [],
            { Class: HistoryGlobalNodeClass.Uncommitted } => [],
            { Class: HistoryGlobalNodeClass.Stash, Stash: { } stash } => StashMenuItems.Build(stash, stashActions).DisabledWhileGated(gate),
            _ => BuildCommitMenu(repo, info),
        };
    }

    private IReadOnlyList<MenuItemModel> BuildCommitMenu(RepoContext repo, HistoryGlobalNodeInfo info)
    {
        var target = new HistoryCommitTarget(repo, info.Id, info.Subject, info.ParentCount > 1, repoInfo.Refs, repoInfo.Remote);
        return commitMenu.Build(target, SelectionFor(info), info.Subject, AncestorTestOfHead());
    }

    private Func<GitObjectId, bool>? AncestorTestOfHead()
    {
        GitObjectId head = repoInfo.Refs.HeadId;
        HistoryGlobalLayout? current = layout;

        if (current is null || head.IsEmpty)
        {
            return null;
        }

        return commit => current.IsAncestorOrSelf(commit, head) != HistoryAncestry.No;
    }

    private IReadOnlyList<MenuItemModel> BuildPillMenu(RepoContext repo, HistoryGlobalHit hit)
    {
        if (hit.Pill is not { HasMenu: true, Kind: not HistoryGlobalPillKind.Stash } pill || layout is null)
        {
            return [];
        }

        var context = new MenuRefContext(repo, RefKindOf(pill.Kind), pill.RefName, layout.IdOf(hit.Row));
        return MenuMerger.Merge(refMenus.SelectMany(contributor => contributor.GetItems(context))).DisabledWhileGated(gate);
    }

    private IReadOnlyList<GitObjectId> SelectionFor(HistoryGlobalNodeInfo info)
    {
        if (layout is null || (info.Row != selectedRow && info.Row != comparedRow))
        {
            return [info.Id];
        }

        return comparedRow < 0 ? [layout.IdOf(selectedRow)] : [layout.IdOf(selectedRow), layout.IdOf(comparedRow)];
    }

    private static MenuRefKind RefKindOf(HistoryGlobalPillKind kind)
    {
        return kind switch
        {
            HistoryGlobalPillKind.RemoteBranch => MenuRefKind.RemoteBranch,
            HistoryGlobalPillKind.Tag => MenuRefKind.Tag,
            _ => MenuRefKind.LocalBranch,
        };
    }

    private void SelectRowOnly(int row)
    {
        selectedRow = row;
        comparedRow = NoRow;
        selectedId = layout is null ? default : layout.IdOf(row);
        RaiseSelectionChanged();
    }

    private void Compare(int row)
    {
        if (layout is null || workspace.Repo is not { } repo)
        {
            return;
        }

        comparedRow = row;
        (int older, int newer) = selectedRow > row ? (selectedRow, row) : (row, selectedRow);
        host.IsDetailsOpen = true;
        _ = host.Details.ShowComparisonAsync(repo, layout.IdOf(older), layout.IdOf(newer));
        RaiseSelectionChanged();
    }

    private async Task OpenInGraphAsync(HistoryGlobalNodeInfo info)
    {
        host.ViewKind = HistoryViewKind.Graph;

        if (info.Class == HistoryGlobalNodeClass.Lost)
        {
            await host.GoToUnreachableCommitAsync(info.Id);
            return;
        }

        if (!IsInGraphScope(info.Id))
        {
            host.Scope = HistoryScopeKind.AllRefs;
            await host.ReloadAsync();
        }

        await host.GoToCommitAsync(info.Id);
    }

    /// <summary>The Graph list shows only what HEAD reaches by default, so any other commit needs every ref loaded first.</summary>
    private bool IsInGraphScope(GitObjectId id)
    {
        if (host.Scope == HistoryScopeKind.AllRefs)
        {
            return true;
        }

        GitObjectId head = repoInfo.Refs.HeadId;
        return layout is not null && !head.IsEmpty && layout.IsAncestorOrSelf(id, head) == HistoryAncestry.Yes;
    }

    private async Task ShowStashAsync(HistoryGlobalNodeInfo info)
    {
        if (info.Stash is { } stash && gate.IsNormal)
        {
            await stashActions.ShowChangesAsync(stash);
        }
    }

    private void RestoreSelection(HistoryGlobalLayout target)
    {
        selectedRow = !selectedId.IsEmpty && target.TryGetRow(selectedId, out int row) ? row : NoRow;
        comparedRow = NoRow;
        RaiseSelectionChanged();
    }

    private void SyncSelectionFromHost()
    {
        GitObjectId id = host.SelectedCommitId();

        if (layout is not null && !id.IsEmpty && id != selectedId && layout.TryGetRow(id, out int row))
        {
            selectedRow = row;
            comparedRow = NoRow;
            selectedId = id;
            RaiseSelectionChanged();
        }
    }

    private HistoryGlobalTooltip? BuildTooltip(HistoryGlobalLayout target, int row)
    {
        if (target.Describe(row) is not { } info)
        {
            return null;
        }

        if (info.Class == HistoryGlobalNodeClass.Uncommitted)
        {
            return new HistoryGlobalTooltip(string.Empty, string.Empty, UncommittedTitle, UncommittedLine(info.Uncommitted), [], UncommittedNote);
        }

        DateTimeOffset when = DateTimeOffset.FromUnixTimeSeconds(info.AuthorTimeUnix);
        string timeText = $"{HistoryTimeText.Exact(when)}{RefSeparator}{HistoryTimeText.Age(when, time.GetUtcNow())}";

        if (info.Class == HistoryGlobalNodeClass.Stash && info.Stash is { } stash)
        {
            string made = stash.Branch is null ? "made on a detached HEAD" : $"made on {stash.Branch}";
            return new HistoryGlobalTooltip($"stash@{{{stash.Index}}}", timeText, stash.Message, string.Empty, [], $"{StashFilesText(stash.Id)}{made}{RefSeparator}click to look inside");
        }

        string title = info.Id.ToShortString(ShortLength);
        string note = info.Class == HistoryGlobalNodeClass.Lost ? LostNote : string.Empty;
        return new HistoryGlobalTooltip(title, timeText, info.Subject, info.AuthorName, TooltipRefs(info.Pills), note) { IsNoteRuled = true };
    }

    private string StashFilesText(GitObjectId stashId)
    {
        if (!stashFileCounts.TryGetValue(stashId, out int count))
        {
            return string.Empty;
        }

        return $"{count} {(count == 1 ? "file" : "files")}{RefSeparator}";
    }

    private static IReadOnlyList<HistoryGlobalTooltipRef> TooltipRefs(ImmutableArray<HistoryGlobalPill> pills)
    {
        var refs = new List<HistoryGlobalTooltipRef>(pills.Length);

        for (int index = 0; index < pills.Length; index++)
        {
            string separator = index < pills.Length - 1 ? RefSeparator : string.Empty;
            refs.Add(new HistoryGlobalTooltipRef(KindWord(pills[index].Kind), pills[index].Text, separator));
        }

        return refs;
    }

    private string UncommittedLine(HistoryGlobalUncommitted state)
    {
        string conflicts = state.Conflicts > 0 ? $"{RefSeparator}{state.Conflicts} conflicts" : string.Empty;
        GitObjectId head = repoInfo.Refs.HeadId;
        string onTop = head.IsEmpty ? string.Empty : $"{RefSeparator}on top of {head.ToShortString(ShortLength)}";
        return $"{state.Staged} staged{RefSeparator}{state.Unstaged} unstaged{conflicts}{onTop}";
    }

    private static string KindWord(HistoryGlobalPillKind kind)
    {
        return kind switch
        {
            HistoryGlobalPillKind.Tag => "tag",
            HistoryGlobalPillKind.RemoteBranch => "remote",
            _ => "branch",
        };
    }

    private int legendHash;

    private void UpdateLegend()
    {
        if (layout is null)
        {
            Legend.Clear();
            legendHash = 0;
            return;
        }

        HistoryGlobalLegendCounts counts = layout.GetLegendCounts();
        string? defaultName = HistoryGlobalRefSetBuilder.DefaultBranchNameOf(repoInfo.Refs.Refs);
        string? headName = repoInfo.Refs.HeadBranch;
        int hash = HashCode.Combine(counts, defaultName, headName, bisect.IsActive);

        if (hash == legendHash)
        {
            return;
        }

        legendHash = hash;
        Legend.Clear();

        foreach (HistoryGlobalLegendItem item in LegendItems(counts, defaultName, headName))
        {
            Legend.Add(item);
        }
    }

    private IEnumerable<HistoryGlobalLegendItem> LegendItems(HistoryGlobalLegendCounts counts, string? defaultName, string? headName)
    {
        if (defaultName is not null)
        {
            yield return new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Default, defaultName, counts.Default, $" default{RefSeparator}{counts.Default}");
        }

        if (headName is null || headName != defaultName)
        {
            yield return new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Current, headName ?? DetachedName, counts.Current, $" current{RefSeparator}{counts.Current} not in {defaultName ?? "default"}");
        }

        yield return new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Other, "Other branches", counts.Other, $"{RefSeparator}{counts.Other}");

        if (counts.Stash > 0)
        {
            yield return new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Stash, "Stashes", counts.Stash, $"{RefSeparator}{counts.Stash}");
        }

        if (counts.Lost > 0)
        {
            yield return new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Lost, "Unreachable", counts.Lost, $"{RefSeparator}{counts.Lost} kept by the reflog");
        }

        if (bisect.IsActive)
        {
            yield return new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Bisect, "Bisect range", counts.Bisect, $"{RefSeparator}{counts.Bisect} commits");
        }

        if (counts.Uncommitted > 0)
        {
            yield return new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Uncommitted, "Uncommitted", counts.Uncommitted, $"{RefSeparator}{counts.Uncommitted} file{(counts.Uncommitted == 1 ? string.Empty : "s")}");
        }
    }
}
