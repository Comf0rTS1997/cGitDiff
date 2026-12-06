using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Diff;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class DiffAlignmentPerfTests
{
    private const int FileLines = 20_000;
    private const int ChangedLines = 2_000;
    private const int ModifiedPairs = ChangedLines / 2;
    private const int VisibleRows = 80;
    private static readonly System.Windows.Input.ICommand NoCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
    {
    });
    private static readonly TimeSpan AlignLimit = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan VisibleWordDiffLimit = TimeSpan.FromMilliseconds(20);

    private readonly ITestOutputHelper output;

    public DiffAlignmentPerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void P5_aligning_a_twenty_thousand_line_file_with_two_thousand_changed_lines_stays_under_the_limit()
    {
        DiffFile file = Parse(BuildFullContextDiff());

        PerfResult result = PerfMeasure.Measure("P5 align 20,000 lines / 2,000 changed", () => DiffAlignment.Align(file.Hunks[0]));

        PerfMeasure.AssertWithin(result, AlignLimit, output);
    }

    [Fact]
    public void P5_parsing_and_aligning_the_same_diff_together_stays_under_the_limit()
    {
        byte[] diff = BuildFullContextDiff();

        PerfResult result = PerfMeasure.Measure("P5 parse + align", () => DiffAlignment.Align(Parse(diff).Hunks[0]));

        PerfMeasure.AssertWithin(result, AlignLimit, output);
    }

    [Fact]
    public void P5_word_diff_of_only_the_visible_pairs_is_cheap()
    {
        DiffFile file = Parse(BuildFullContextDiff());
        DiffSplitRow[] rows = DiffAlignment.Align(file.Hunks[0]);
        DiffSplitRow[] visible = rows.Where(r => r.Kind == DiffSplitRowKind.Changed).Take(VisibleRows).ToArray();

        PerfResult result = PerfMeasure.Measure("P5 word diff of visible pairs", () =>
        {
            var cache = new DiffWordDiffCache();

            foreach (DiffSplitRow row in visible)
            {
                cache.Get(file.Hunks[0].Lines[row.LeftIndex].Text, file.Hunks[0].Lines[row.RightIndex].Text);
            }
        });

        PerfMeasure.AssertWithin(result, VisibleWordDiffLimit, output);
    }

    [Fact]
    public void P5_laying_out_the_document_rows_of_the_twenty_thousand_line_diff_stays_under_the_limit()
    {
        DiffFile file = Parse(BuildFullContextDiff());
        var actions = new DiffRowActions(false, false, false, NoCommand, NoCommand, NoCommand, NoCommand);

        PerfResult inline = PerfMeasure.Measure("P5 document rows inline", () => DiffDocumentBuilder.Build(new DiffDocumentInputs(file, DiffViewMode.Inline, DiffExpansion.Empty, null, null, false, actions)));
        PerfResult split = PerfMeasure.Measure("P5 document rows split", () => DiffDocumentBuilder.Build(new DiffDocumentInputs(file, DiffViewMode.Split, DiffExpansion.Empty, null, null, false, actions)));

        PerfMeasure.AssertWithin(inline, AlignLimit, output);
        PerfMeasure.AssertWithin(split, AlignLimit, output);
    }

    [Fact]
    public void The_synthetic_diff_holds_the_stated_shape()
    {
        DiffFile file = Parse(BuildFullContextDiff());

        Assert.Equal(FileLines + ModifiedPairs, file.Hunks[0].Lines.Length);
        Assert.Equal(ChangedLines, file.Hunks[0].Lines.Count(l => l.Kind is DiffLineKind.Added or DiffLineKind.Removed));
    }

    private static DiffFile Parse(byte[] diff)
    {
        return DiffGitParser.Parse(diff).Single();
    }

    private static byte[] BuildFullContextDiff()
    {
        int step = FileLines / ModifiedPairs;
        var text = new StringBuilder();
        text.Append("diff --git a/big.txt b/big.txt\nindex 1111111..2222222 100644\n--- a/big.txt\n+++ b/big.txt\n");
        text.Append($"@@ -1,{FileLines} +1,{FileLines} @@\n");

        for (int i = 1; i <= FileLines; i++)
        {
            if (i % step == 0)
            {
                text.Append($"-    var value{i} = Compute(first{i}, second{i});\n+    var value{i} = ComputeAll(first{i}, second{i}, third);\n");
            }
            else
            {
                text.Append($"     var value{i} = Compute(first{i}, second{i}); // unchanged\n");
            }
        }

        return Encoding.UTF8.GetBytes(text.ToString());
    }
}
