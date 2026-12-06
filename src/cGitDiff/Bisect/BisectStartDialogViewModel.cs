using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;
using cGitDiff.RichText;
using cGitDiff.Shell;

namespace cGitDiff.Bisect;

/// <summary>One commit line in the start dialog: its role pill, its short id and its subject.</summary>
public sealed record BisectStartRow(BisectChipKind Kind, string Label, string ShortId, string Subject);

/// <summary>What the start dialog says: the two commits with their roles, how many commits lie between and about how many steps it takes.</summary>
public sealed class BisectStartDialogViewModel
{
    private const string GoodLabel = "start · good";
    private const string BadLabel = "end · bad";

    public BisectStartDialogViewModel(BisectPlan plan)
    {
        Good = RowOf(BisectChipKind.Good, GoodLabel, plan.Good);
        Bad = RowOf(BisectChipKind.Bad, BadLabel, plan.Bad);
        Summary = BisectText.StartSummary(plan);
    }

    public RichTextLine Intro => BisectText.StartIntro();

    public BisectStartRow Good { get; }

    public BisectStartRow Bad { get; }

    public string Summary { get; }

    private static BisectStartRow RowOf(BisectChipKind kind, string label, HistoryCommitHeader header)
    {
        return new BisectStartRow(kind, label, ShellFormat.ShortId(header.Id), header.Subject);
    }
}
