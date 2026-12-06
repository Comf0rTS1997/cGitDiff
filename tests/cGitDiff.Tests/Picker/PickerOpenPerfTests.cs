using cGitDiff.Picker;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Pickers;

[Trait("Category", "Perf")]
[Collection(PerfCollection.Name)]
public sealed class PickerOpenPerfTests
{
    private const int BranchCount = 5000;
    private static readonly TimeSpan OpenLimit = TimeSpan.FromMilliseconds(250);

    private readonly ITestOutputHelper output;

    public PickerOpenPerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public async Task P6_OpeningTheBranchPickerOnFiveThousandBranches_StaysUnderAQuarterSecond()
    {
        using var kit = new PickerTestKit();
        var branches = Enumerable.Range(0, BranchCount).Select(number => PickerData.Local($"feature/team-{number % 40}/task-{number}", $"origin/feature/team-{number % 40}/task-{number}", 0, 0, null)).ToList();
        kit.Refs.Refs = PickerData.Refs(branches, [], "feature/team-0/task-0");
        using var picker = kit.CreateBranchPicker();
        kit.Focus("repo");
        await picker.ReloadAsync();

        var result = await PerfMeasure.MeasureAsync(
            "P6 branch picker open, 5000 branches",
            async () =>
            {
                picker.Close();
                picker.OpenCommand.Execute(null);
                await picker.ReloadAsync();
            });

        Assert.Equal(BranchCount, picker.Items.Count);
        PerfMeasure.AssertWithin(result, OpenLimit, output);
    }
}
