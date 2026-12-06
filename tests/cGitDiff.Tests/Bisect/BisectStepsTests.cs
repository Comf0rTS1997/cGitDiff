using System.Text.RegularExpressions;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Bisect;

public sealed partial class BisectStepsTests : IDisposable
{
    private readonly BisectTestServices bisect = BisectTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(10, 2)]
    public void Steps_follow_the_estimate_git_prints(int commitsInPlay, int steps)
    {
        Assert.Equal(steps, BisectSteps.Estimate(commitsInPlay));
    }

    [Fact]
    public async Task The_counts_match_what_git_says_about_the_first_commit_to_test()
    {
        IReadOnlyList<GitObjectId> ids = BisectScenario.Linear(repo, 40, 30);
        RepoContext context = await bisect.OpenAsync(repo);

        foreach (int length in new[] { 2, 3, 4, 5, 6, 7, 8, 9, 12, 16, 17, 24, 31, 32, 33, 40 })
        {
            string text = repo.Git("bisect", "start", ids[length].ToString(), ids[0].ToString());
            Match said = Said().Match(text);
            BisectState? state = await bisect.Service.ReadAsync(context, CancellationToken.None);
            repo.Git("bisect", "reset");

            Assert.True(said.Success, text);
            Assert.NotNull(state);
            Assert.Equal((int.Parse(said.Groups["left"].Value), int.Parse(said.Groups["steps"].Value)), (state.Right, state.StepsLeft));
            Assert.Equal(length, state.Candidates.Count);
        }
    }

    [GeneratedRegex(@"Bisecting: (?<left>\d+) revisions? left to test after this \(roughly (?<steps>\d+) steps?\)")]
    private static partial Regex Said();
}
