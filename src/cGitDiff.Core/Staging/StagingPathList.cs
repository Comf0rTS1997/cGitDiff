using System.Text;

namespace cGitDiff.Core.Staging;

/// <summary>Turns path lists into git stdin and into argument batches that stay under the Windows command line limit.</summary>
internal static class StagingPathList
{
    private const int ArgumentBudgetChars = 20000;
    private const char Nul = '\0';

    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>NUL-terminated paths, the input format of --pathspec-file-nul.</summary>
    public static byte[] ToNulStdin(IReadOnlyList<string> paths)
    {
        var builder = new StringBuilder();

        foreach (string path in paths)
        {
            Validate(path);
            builder.Append(path).Append(Nul);
        }

        return Utf8.GetBytes(builder.ToString());
    }

    /// <summary>Splits paths into runs whose combined length fits one command line.</summary>
    public static IEnumerable<string[]> ToArgumentBatches(IReadOnlyList<string> paths)
    {
        var batch = new List<string>();
        int length = 0;

        foreach (string path in paths)
        {
            Validate(path);

            if (batch.Count > 0 && length + path.Length > ArgumentBudgetChars)
            {
                yield return [.. batch];
                batch.Clear();
                length = 0;
            }

            batch.Add(path);
            length += path.Length + 1;
        }

        if (batch.Count > 0)
        {
            yield return [.. batch];
        }
    }

    private static void Validate(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Contains(Nul))
        {
            throw new ArgumentException("A path must not be empty or contain a NUL character.", nameof(path));
        }
    }
}
