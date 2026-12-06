using System.Globalization;

namespace cGitDiff.Core.Patch;

/// <summary>Parses "git apply --numstat -z": added, deleted and path per file, with dashes for a binary file.</summary>
internal static class PatchNumstatParser
{
    private const char Nul = '\0';
    private const char Tab = '\t';
    private const string BinaryCount = "-";
    private const int PartCount = 3;

    public static IReadOnlyList<PatchFileChange> Parse(string stdout)
    {
        var files = new List<PatchFileChange>();

        foreach (string record in stdout.Split(Nul, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = record.Split(Tab, PartCount);

            if (parts.Length < PartCount)
            {
                continue;
            }

            bool isBinary = parts[0] == BinaryCount;
            int added = isBinary ? 0 : int.Parse(parts[0], CultureInfo.InvariantCulture);
            int deleted = isBinary ? 0 : int.Parse(parts[1], CultureInfo.InvariantCulture);
            files.Add(new PatchFileChange(parts[2], added, deleted, isBinary));
        }

        return files;
    }
}
