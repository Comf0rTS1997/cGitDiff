using System.Globalization;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Shell;

namespace cGitDiff.Bisect;

/// <summary>What the status strip shows while bisecting: last good, how many commits on each side, the commit under test and the bad one.</summary>
public sealed class BisectStripViewModel
{
    public const string FirstBadFoundText = "‹ first bad commit found ›";
    public const string SkippedOnlyText = "‹ only skipped commits are left ›";

    private const string LeftFormat = "‹ {0}";
    private const string RightFormat = "{0} ›";
    private const string LastGoodTip = "Last good";
    private const string TestTip = "Checked out for testing";
    private const string BadTip = "Bad";
    private const string FirstBadTip = "First bad commit";
    private const string LeftTipFormat = "{0} between the last good one and the commit under test";
    private const string RightTipFormat = "{0} between the commit under test and the bad one";
    private const string TipFormat = "{0} — {1}";
    private const string Commit = "commit";

    public BisectStripViewModel(BisectState state, Func<GitObjectId, Task> show)
    {
        bool found = state.Phase == BisectPhase.FirstBadFound;
        IsDone = !state.IsTesting;
        LastGood = Chip(state, BisectChipKind.Good, state.LastGood, LastGoodTip, show);
        Bad = Chip(state, found ? BisectChipKind.FirstBad : BisectChipKind.Bad, state.Bad, found ? FirstBadTip : BadTip, show);
        Test = state.IsTesting ? Chip(state, BisectChipKind.Test, state.Test, TestTip, show) : null;
        LeftText = string.Format(CultureInfo.InvariantCulture, LeftFormat, state.Left);
        RightText = string.Format(CultureInfo.InvariantCulture, RightFormat, state.Right);
        LeftToolTip = string.Format(CultureInfo.InvariantCulture, LeftTipFormat, BisectText.Plural(state.Left, Commit));
        RightToolTip = string.Format(CultureInfo.InvariantCulture, RightTipFormat, BisectText.Plural(state.Right, Commit));
        DoneText = found ? FirstBadFoundText : SkippedOnlyText;
    }

    public bool IsDone { get; }

    public BisectStripChip LastGood { get; }

    public BisectStripChip? Test { get; }

    public BisectStripChip Bad { get; }

    public string LeftText { get; }

    public string RightText { get; }

    public string LeftToolTip { get; }

    public string RightToolTip { get; }

    public string DoneText { get; }

    private static BisectStripChip Chip(BisectState state, BisectChipKind kind, GitObjectId id, string role, Func<GitObjectId, Task> show)
    {
        string subject = state.HeaderOf(id)?.Subject ?? string.Empty;
        string tip = subject.Length == 0 ? role : string.Format(CultureInfo.InvariantCulture, TipFormat, role, subject);
        return new BisectStripChip(kind, id, ShellFormat.ShortId(id), tip, show);
    }
}
