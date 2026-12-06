using System.Text;
using cGitDiff.Core.Diff;

namespace cGitDiff.Tests.Diff;

/// <summary>The in-process line diff must treat whitespace the way git -b and -w do.</summary>
public sealed class DiffReviewFixWhitespaceTests
{
    private static DiffHunk[] Diff(string oldText, string newText, DiffWhitespaceMode whitespace)
    {
        return DiffLineDiffer.Diff(
            DiffTextLines.Split(Encoding.UTF8.GetBytes(oldText)),
            DiffTextLines.Split(Encoding.UTF8.GetBytes(newText)),
            new DiffOptions(3, whitespace));
    }

    [Fact]
    public void Ignoring_whitespace_amount_still_tells_leading_whitespace_from_none()
    {
        Assert.NotEmpty(Diff("foo\n", "  foo\n", DiffWhitespaceMode.IgnoreChanges));
        Assert.Empty(Diff("  foo\n", "      foo\n", DiffWhitespaceMode.IgnoreChanges));
    }

    [Fact]
    public void Ignoring_whitespace_amount_ignores_trailing_whitespace()
    {
        Assert.Empty(Diff("foo\n", "foo   \n", DiffWhitespaceMode.IgnoreChanges));
    }

    [Fact]
    public void Ignoring_all_whitespace_ignores_leading_whitespace_too()
    {
        Assert.Empty(Diff("foo\n", "  foo\n", DiffWhitespaceMode.IgnoreAll));
    }

    [Fact]
    public async Task The_in_process_diff_agrees_with_git_dash_b_on_leading_whitespace()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("f.txt", "foo\nbar\n", "base");
        repo.Write("f.txt", "  foo\nbar\n");
        var service = DiffTestKit.CreateService();
        var open = await DiffTestKit.OpenAsync(repo);

        DiffFile byGit = await service.GetFileDiffAsync(open, new DiffTarget.WorkingTreeVsIndex(), "f.txt", new DiffOptions(3, DiffWhitespaceMode.IgnoreChanges), CancellationToken.None);

        Assert.NotEmpty(byGit.Hunks);
        Assert.Equal(byGit.Hunks.Length, Diff("foo\nbar\n", "  foo\nbar\n", DiffWhitespaceMode.IgnoreChanges).Length);
    }
}
