using cGitDiff.Picker;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Pickers;

[Trait("Category", "Perf")]
[Collection(PerfCollection.Name)]
public sealed class PickerFilterPerfTests
{
    private const int RowCount = 5000;
    private static readonly TimeSpan FilterLimit = TimeSpan.FromMilliseconds(16);

    private readonly ITestOutputHelper output;

    public PickerFilterPerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void P6_FilteringFiveThousandRows_FitsAFrame()
    {
        var rows = Enumerable.Range(0, RowCount)
            .Select(number => new PickerRow($"id{number}", $"feature/team-{number % 40}/task-{number}-implement-something-long"))
            .ToList();

        var result = PerfMeasure.Measure("P6 picker filter 5000 rows", () => PickerFilter.Apply(rows, "task-4"));

        PerfMeasure.AssertWithin(result, FilterLimit, output);
    }

    [Fact]
    public void P6_BuildingTheListWithNoFilter_FitsAFrameToo()
    {
        var rows = Enumerable.Range(0, RowCount).Select(number => new PickerRow($"id{number}", $"branch-{number}")).ToList();

        var result = PerfMeasure.Measure("P6 picker unfiltered 5000 rows", () => PickerFilter.Apply(rows, string.Empty));

        PerfMeasure.AssertWithin(result, FilterLimit, output);
    }
}
