using System.Collections.Immutable;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.Stash;

namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    private const int InitialLabels = 64;
    private const string StashPrefix = "stash@{";
    private const string StashSuffix = "}";
    private const string UncommittedTooltip = "Uncommitted changes";
    private const string OverflowTooltipSeparator = ", ";

    private int[] labelRows = [];
    private double[] labelWidth = [];
    private ImmutableArray<HistoryGlobalPill>[] labelPills = [];
    private byte[] labelBand = [];
    private double[] labelFrom = [];
    private int labelCount;
    private HistoryGlobalUncommitted uncommitted;

    private void InitializeLabels()
    {
        ResizeLabelArrays(InitialLabels);
    }

    private void ExtendLabels(int row)
    {
        ImmutableArray<HistoryGlobalPill> pills = PillsOfRow(row, store.IdOf(row));

        if (!pills.IsDefaultOrEmpty)
        {
            AddLabel(row, pills);
        }
    }

    private void AddLabel(int row, ImmutableArray<HistoryGlobalPill> pills)
    {
        if (labelCount == labelRows.Length)
        {
            ResizeLabelArrays(labelRows.Length * GrowthFactor);
        }

        labelRows[labelCount] = row;
        labelPills[labelCount] = pills;
        labelWidth[labelCount] = WidthOfLabel(row, pills);
        labelCount++;
    }

    private double WidthOfLabel(int row, ImmutableArray<HistoryGlobalPill> pills)
    {
        if (row != wipRow)
        {
            return HistoryGlobalPillMetrics.LabelWidthOf(pills, measurer);
        }

        HistoryGlobalPill reserved = UncommittedPill(new HistoryGlobalUncommitted(Count: HistoryGlobalMetrics.UncommittedCap, Staged: 0, Unstaged: 0, Conflicts: 0));
        return HistoryGlobalPillMetrics.LabelWidthOf([reserved], measurer);
    }

    private ImmutableArray<HistoryGlobalPill> PillsOfRow(int row, GitObjectId id)
    {
        if (row == wipRow)
        {
            return IsHidden(row) ? default : [UncommittedPill(uncommitted)];
        }

        if (refs.StashById.TryGetValue(id, out StashEntry? stash))
        {
            return [StashPill(stash)];
        }

        ImmutableArray<HistoryGlobalPill> refPills = refs.PillsById.TryGetValue(id, out ImmutableArray<HistoryGlobalPill> found) ? found : [];

        if (bisectMarks.TryGetValue(row, out BisectMark mark))
        {
            refPills = refPills.Insert(0, BisectPill(mark));
        }

        return refPills.IsEmpty ? default : CapPills(refPills);
    }

    private static HistoryGlobalPill BisectPill(BisectMark mark)
    {
        (HistoryGlobalPillKind kind, string text) = mark switch
        {
            BisectMark.Good => (HistoryGlobalPillKind.BisectGood, "good"),
            BisectMark.Bad => (HistoryGlobalPillKind.BisectBad, "bad"),
            BisectMark.Skipped => (HistoryGlobalPillKind.BisectSkipped, "skipped"),
            BisectMark.Testing => (HistoryGlobalPillKind.BisectTesting, "testing"),
            _ => (HistoryGlobalPillKind.BisectFirstBad, "first bad"),
        };

        return new HistoryGlobalPill(kind, text, string.Empty, $"Bisect: {text}");
    }

    private static ImmutableArray<HistoryGlobalPill> CapPills(ImmutableArray<HistoryGlobalPill> pills)
    {
        if (pills.Length <= HistoryGlobalMetrics.MaxPillsPerLabel)
        {
            return pills;
        }

        int shown = HistoryGlobalMetrics.MaxPillsPerLabel - 1;
        ImmutableArray<HistoryGlobalPill>.Builder builder = ImmutableArray.CreateBuilder<HistoryGlobalPill>(HistoryGlobalMetrics.MaxPillsPerLabel);
        builder.AddRange(pills.Take(shown));
        int hidden = pills.Length - shown;
        string text = "+" + (hidden > 99 ? HistoryGlobalMetrics.OverflowCountCap : hidden.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string tooltip = string.Join(OverflowTooltipSeparator, pills.Skip(shown).Select(pill => pill.Text));
        builder.Add(new HistoryGlobalPill(HistoryGlobalPillKind.Overflow, text, string.Empty, tooltip));
        return builder.MoveToImmutable();
    }

    private static HistoryGlobalPill StashPill(StashEntry stash)
    {
        string text = StashPrefix + stash.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) + StashSuffix;
        return new HistoryGlobalPill(HistoryGlobalPillKind.Stash, text, string.Empty, stash.Message) { StashIndex = stash.Index };
    }

    private static HistoryGlobalPill UncommittedPill(HistoryGlobalUncommitted state)
    {
        string count = state.Count > HistoryGlobalMetrics.UncommittedCap
            ? HistoryGlobalMetrics.UncommittedCap.ToString(System.Globalization.CultureInfo.InvariantCulture) + "+"
            : state.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string text = count + HistoryGlobalMetrics.UncommittedSuffix;
        return new HistoryGlobalPill(HistoryGlobalPillKind.Uncommitted, text, string.Empty, UncommittedTooltip);
    }

    private void ResizeLabelArrays(int capacity)
    {
        Array.Resize(ref labelRows, capacity);
        Array.Resize(ref labelWidth, capacity);
        Array.Resize(ref labelPills, capacity);
        Array.Resize(ref labelBand, capacity);
        Array.Resize(ref labelFrom, capacity);
    }

    /// <summary>Builds the label table again from the current refs; true when any label changed its width.</summary>
    private bool RebuildLabels()
    {
        double[] oldWidths = labelWidth.AsSpan(0, labelCount).ToArray();
        int[] oldRows = labelRows.AsSpan(0, labelCount).ToArray();
        labelCount = 0;
        var labeled = new SortedSet<int>();

        foreach (GitObjectId id in refs.PillsById.Keys.Concat(refs.StashById.Keys))
        {
            if (store.TryGetIndex(id, out int row))
            {
                labeled.Add(row);
            }
        }

        if (wipRow >= 0 && !IsHidden(wipRow))
        {
            labeled.Add(wipRow);
        }

        labeled.UnionWith(bisectMarks.Keys);

        foreach (int row in labeled)
        {
            ImmutableArray<HistoryGlobalPill> pills = PillsOfRow(row, store.IdOf(row));

            if (!pills.IsDefaultOrEmpty)
            {
                AddLabel(row, pills);
            }
        }

        return !oldRows.AsSpan().SequenceEqual(labelRows.AsSpan(0, labelCount)) || !oldWidths.AsSpan().SequenceEqual(labelWidth.AsSpan(0, labelCount));
    }
}
