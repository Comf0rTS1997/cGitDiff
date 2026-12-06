using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Support;

/// <summary>Every perf test and every WPF test joins this collection, so nothing runs beside a measurement and the perf repos are shared.</summary>
[CollectionDefinition(PerfCollection.Name)]
public sealed class PerfCollection : ICollectionFixture<LargeRepoFixture>, ICollectionFixture<HugeRepoFixture>, ICollectionFixture<WpfAppFixture>
{
    public const string Name = "Perf";
}
