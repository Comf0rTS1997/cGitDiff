using System.Text;

namespace cGitDiff.Core.Staging;

/// <summary>Encodes patch text for git's stdin; a patch must end with a line break or git rejects it as corrupt.</summary>
internal static class StagingPatchText
{
    private static readonly UTF8Encoding Utf8 = new(false);

    public static byte[] ToBytes(string patch)
    {
        if (string.IsNullOrEmpty(patch))
        {
            throw new ArgumentException("A patch must not be empty.", nameof(patch));
        }

        return Utf8.GetBytes(patch.EndsWith('\n') ? patch : patch + '\n');
    }
}
