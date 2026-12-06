using System.Text;
using cGitDiff.Core.Status;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Changes;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class ChangesStatusParserPerfTests
{
    private const int EntryCount = 20_000;
    private const int RenameEvery = 50;
    private const int UntrackedEvery = 10;
    private const int FolderCount = 400;
    private const string ZeroId = "0000000000000000000000000000000000000000";
    private static readonly TimeSpan ParseLimit = TimeSpan.FromMilliseconds(100);

    private readonly ITestOutputHelper output;

    public ChangesStatusParserPerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void P4_parsing_twenty_thousand_status_entries_stays_under_the_limit()
    {
        byte[] data = BuildStatusOutput();

        PerfResult result = PerfMeasure.Measure("P4 parse 20,000 status entries", () => StatusParser.Parse(data));

        PerfMeasure.AssertWithin(result, ParseLimit, output);
    }

    [Fact]
    public void The_synthetic_output_really_holds_twenty_thousand_entries()
    {
        StatusWorkingTree status = StatusParser.Parse(BuildStatusOutput());

        Assert.Equal(EntryCount, status.Entries.Length);
        Assert.Contains(status.Entries, entry => entry.OriginalPath is not null);
        Assert.Contains(status.Entries, entry => entry.IsUntracked);
    }

    private static byte[] BuildStatusOutput()
    {
        var builder = new StringBuilder();
        builder.Append("# branch.oid ").Append(ZeroId).Append('\0');
        builder.Append("# branch.head main\0# branch.upstream origin/main\0# branch.ab +2 -1\0");

        for (int i = 0; i < EntryCount; i++)
        {
            string path = $"src/module{i % FolderCount}/deeply/nested/file{i}.cs";

            if (i % RenameEvery == 0)
            {
                builder.Append($"2 R. N... 100644 100644 100644 {ZeroId} {ZeroId} R100 {path}\0old/{path}\0");
            }
            else if (i % UntrackedEvery == 0)
            {
                builder.Append($"? {path}\0");
            }
            else
            {
                builder.Append($"1 .M N... 100644 100644 100644 {ZeroId} {ZeroId} {path}\0");
            }
        }

        return Encoding.UTF8.GetBytes(builder.ToString());
    }
}
