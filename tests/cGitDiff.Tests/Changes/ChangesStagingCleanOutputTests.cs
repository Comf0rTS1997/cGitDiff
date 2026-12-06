using System.Text;
using cGitDiff.Core.Staging;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesStagingCleanOutputTests
{
    [Fact]
    public void Reads_plain_paths_and_folders()
    {
        IReadOnlyList<string> paths = Parse("Would remove loose.txt\nWould remove junk/\nWould remove a b.txt\n");

        Assert.Equal(["loose.txt", "junk/", "a b.txt"], paths.ToArray());
    }

    [Fact]
    public void Skips_lines_that_are_not_removals()
    {
        IReadOnlyList<string> paths = Parse("Would skip repository nested/\nWould remove one.txt\r\n");

        Assert.Equal(["one.txt"], paths.ToArray());
    }

    [Fact]
    public void Undoes_c_style_quoting_including_octal_utf8_bytes()
    {
        IReadOnlyList<string> paths = Parse("Would remove \"t\\303\\251st \\\"q\\\" \\\\ \\t.txt\"\n");

        Assert.Equal(["t\u00e9st \"q\" \\ \t.txt"], paths.ToArray());
    }

    [Fact]
    public void Gives_nothing_for_empty_output()
    {
        Assert.Empty(Parse(string.Empty));
    }

    private static IReadOnlyList<string> Parse(string text)
    {
        return StagingCleanOutput.Parse(Encoding.UTF8.GetBytes(text));
    }
}
