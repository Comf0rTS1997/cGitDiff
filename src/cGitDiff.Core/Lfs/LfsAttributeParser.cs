using System.Text;

namespace cGitDiff.Core.Lfs;

/// <summary>Builds the stdin of "git check-attr -z --stdin filter" and reads which paths carry filter=lfs.</summary>
internal static class LfsAttributeParser
{
    private const string FilterValue = "lfs";
    private const char Nul = '\0';
    private const int FieldsPerPath = 3;
    private const int ValueOffset = 2;

    public static byte[] BuildInput(IReadOnlyList<string> paths)
    {
        var builder = new StringBuilder();

        foreach (string path in paths)
        {
            builder.Append(path).Append(Nul);
        }

        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    public static HashSet<string> ParseTracked(string stdout)
    {
        var tracked = new HashSet<string>(StringComparer.Ordinal);
        string[] fields = stdout.Split(Nul);

        for (int index = 0; index + ValueOffset < fields.Length; index += FieldsPerPath)
        {
            if (string.Equals(fields[index + ValueOffset], FilterValue, StringComparison.Ordinal))
            {
                tracked.Add(fields[index]);
            }
        }

        return tracked;
    }
}
