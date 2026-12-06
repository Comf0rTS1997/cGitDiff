using cGitDiff.Core.Git;

namespace cGitDiff.Core.Merge;

/// <summary>Guards user-supplied names and revisions before they become positional git arguments.</summary>
internal static class MergeArgument
{
    private const char OptionPrefix = '-';

    public static string Require(string? value, string what)
    {
        if (string.IsNullOrWhiteSpace(value) || value[0] == OptionPrefix)
        {
            throw new GitError([], GitError.NotStartedExitCode, string.Empty, $"{what} cannot be empty or start with '-': '{value}'.");
        }

        return value;
    }
}
