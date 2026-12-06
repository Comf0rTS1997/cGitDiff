using System.Text;
using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Repo;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class RepoRefParserPerfTests
{
    private const int LocalBranches = 1_000;
    private const int RemoteBranches = 3_500;
    private const int Tags = 500;
    private static readonly TimeSpan ParseLimit = TimeSpan.FromMilliseconds(50);

    private readonly ITestOutputHelper output;

    public RepoRefParserPerfTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void P6_parsing_five_thousand_refs_stays_under_the_limit()
    {
        byte[] data = BuildForEachRefOutput();

        PerfResult result = PerfMeasure.Measure("P6 parse 5,000 refs", () => ParseAll(data));

        PerfMeasure.AssertWithin(result, ParseLimit, output);
    }

    [Fact]
    public void The_synthetic_output_really_holds_five_thousand_refs()
    {
        RepoRefs refs = ParseAll(BuildForEachRefOutput());

        Assert.Equal(LocalBranches, refs.Branches.Count);
        Assert.Equal(RemoteBranches, refs.RemoteBranches.Count);
        Assert.Equal(Tags, refs.Tags.Count);
    }

    private static RepoRefs ParseAll(byte[] data)
    {
        var parser = new RepoRefParser();
        ReadOnlySpan<byte> rest = data;

        while (!rest.IsEmpty)
        {
            int end = rest.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];
            parser.Add(line);
        }

        return parser.Build(new RepoHeadInfo("branch-0", GitObjectId.Empty));
    }

    private static byte[] BuildForEachRefOutput()
    {
        var text = new StringBuilder();

        for (int i = 0; i < LocalBranches; i++)
        {
            string track = i % 7 == 0 ? "ahead 2, behind 1" : string.Empty;
            text.Append($"{IdOf(i)}\0refs/heads/branch-{i}\0\0refs/remotes/origin/branch-{i}\0origin/branch-{i}\0{track}\0{(i == 0 ? "*" : " ")}\0\0{1_700_000_000 + i}\0\0Subject of commit {i}\n");
        }

        for (int i = 0; i < RemoteBranches; i++)
        {
            text.Append($"{IdOf(i)}\0refs/remotes/origin/remote-{i}\0\0\0\0\0 \0\0{1_700_000_000 + i}\0\0Subject of commit {i}\n");
        }

        for (int i = 0; i < Tags; i++)
        {
            text.Append($"{IdOf(i + 7)}\0refs/tags/v{i}\0{IdOf(i)}\0\0\0\0 \0\0{1_700_000_000 + i}\0\0Release {i}\n");
        }

        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static string IdOf(int seed)
    {
        return seed.ToString("x8").PadLeft(GitObjectId.Sha1HexLength, 'a');
    }
}
