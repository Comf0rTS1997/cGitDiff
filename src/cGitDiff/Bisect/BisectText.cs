using System.Globalization;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.RichText;
using cGitDiff.Shell;

namespace cGitDiff.Bisect;

/// <summary>Every sentence the bisect feature shows, in one place so the wording stays consistent.</summary>
public static class BisectText
{
    public const string SkippedOnlyToast = "Only skipped commits are left — see the bar above";
    public const string EndedOutside = "The bisect was ended outside cGitDiff";
    public const string StashRestored = "Your stashed changes are back";
    public const string StartedToast = "Bisect mode — test the checked-out commit, then mark it good or bad";
    public const string BackOnCommit = "the commit you started from";
    public const string NotAvailableInBisect = "Not available in bisect mode";
    public const string CannotMarkReason = "Only commits between the last good one and the bad one can be marked";
    public const string FinishedReason = "The bisect has finished; end it to go back";
    public const string SelectOneReason = "Select one commit to mark it";

    private const string ModeLead = "Bisect mode";
    private const string SkippedOnlyLead = "Only skipped commits are left";
    private const string TestingMiddle = " — testing ";
    private const string TestingAdvice = ". Build and try it, then mark it. ";
    private const string FirstBadTail = " is the first bad commit";
    private const string FirstBadDetailFormat = " — {0} · {1}, {2}";
    private const string SkippedOnlyMiddle = " — the first bad commit is one of ";
    private const string IntroBefore = "cGitDiff checks out the commits between these two one at a time; mark each one ";
    private const string IntroBetween = " or ";
    private const string IntroAfter = " until the first bad commit is found.";
    private const string MarkedFormat = "Marked {0} — now testing {1}";
    private const string FoundFormat = "Found it: {0} is the first bad commit";
    private const string EndedFormat = "Bisect ended — back on {0}";
    private const string SettlesItText = "The next mark settles it.";
    private const string MoreStepsFormat = "About {0} more steps.";
    private const string OneMoreStepText = "About 1 more step.";
    private const string StartAdvice = "The older commit is the good one. Uncommitted changes are stashed and come back when the bisect ends. Until you finish or end the bisect, only History works.";
    private const string IdSeparator = ", ";
    private const string DotSeparator = " · ";

    public static string Plural(int count, string noun)
    {
        return count == 1 ? $"1 {noun}" : string.Create(CultureInfo.InvariantCulture, $"{count} {noun}s");
    }

    public static string VerdictWord(BisectVerdict verdict)
    {
        return verdict switch
        {
            BisectVerdict.Good => "good",
            BisectVerdict.Bad => "bad",
            _ => "skipped",
        };
    }

    /// <summary>The start dialog's first paragraph, with the two verdict words in bold.</summary>
    public static RichTextLine StartIntro()
    {
        return RichTextLine.Of(
            RichTextRun.Plain(IntroBefore),
            RichTextRun.Bold("good"),
            RichTextRun.Plain(IntroBetween),
            RichTextRun.Bold("bad"),
            RichTextRun.Plain(IntroAfter));
    }

    /// <summary>The testing bar's text: bold lead-in, the id in the code font, then the message and the steps.</summary>
    public static RichTextLine StateBarTesting(BisectState state)
    {
        string subject = state.HeaderOf(state.Test)?.Subject ?? string.Empty;
        string message = subject.Length > 0 ? " " + subject : string.Empty;
        return RichTextLine.Of(
            RichTextRun.Bold(ModeLead),
            RichTextRun.Plain(TestingMiddle),
            RichTextRun.Mono(ShellFormat.ShortId(state.Test)),
            RichTextRun.Plain(message + TestingAdvice + StepsLeft(state.StepsLeft)));
    }

    /// <summary>The found bar's text: the id and the sentence in bold, then message, author and age.</summary>
    public static RichTextLine StateBarFirstBad(BisectState state, DateTimeOffset now)
    {
        HistoryCommitHeader? header = state.HeaderOf(state.Bad);
        string detail = header is null
            ? string.Empty
            : string.Format(CultureInfo.InvariantCulture, FirstBadDetailFormat, header.Subject, header.AuthorName, ShellFormat.Age(header.AuthorTime, now));
        return RichTextLine.Of(RichTextRun.BoldMono(ShellFormat.ShortId(state.Bad)), RichTextRun.Bold(FirstBadTail), RichTextRun.Plain(detail));
    }

    /// <summary>The skipped-only bar's text: bold lead-in and the possible commits in the code font.</summary>
    public static RichTextLine StateBarSkippedOnly(BisectState state)
    {
        var runs = new List<RichTextRun> { RichTextRun.Bold(SkippedOnlyLead), RichTextRun.Plain(SkippedOnlyMiddle) };

        for (int index = 0; index < state.Possible.Count; index++)
        {
            runs.Add(RichTextRun.Plain(index == 0 ? string.Empty : IdSeparator));
            runs.Add(RichTextRun.Mono(ShellFormat.ShortId(state.Possible[index])));
        }

        runs.Add(RichTextRun.Plain("."));
        return new RichTextLine(runs);
    }

    public static string Marked(BisectVerdict verdict, GitObjectId testing)
    {
        return string.Format(CultureInfo.InvariantCulture, MarkedFormat, VerdictWord(verdict), ShellFormat.ShortId(testing));
    }

    public static string Found(GitObjectId firstBad)
    {
        return string.Format(CultureInfo.InvariantCulture, FoundFormat, ShellFormat.ShortId(firstBad));
    }

    public static string Ended(string? branch)
    {
        return string.Format(CultureInfo.InvariantCulture, EndedFormat, branch ?? BackOnCommit);
    }

    public static string StartSummary(BisectPlan plan)
    {
        int steps = Math.Max(1, plan.Steps);
        return $"{Plural(plan.InBetween, "commit")} in between{DotSeparator}about {Plural(steps, "step")}. {StartAdvice}";
    }

    private static string StepsLeft(int steps)
    {
        return steps switch
        {
            0 => SettlesItText,
            1 => OneMoreStepText,
            _ => string.Format(CultureInfo.InvariantCulture, MoreStepsFormat, steps),
        };
    }
}
