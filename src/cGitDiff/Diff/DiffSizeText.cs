using System.Globalization;

namespace cGitDiff.Diff;

/// <summary>Writes a byte count the way file sizes read in a diff header.</summary>
public static class DiffSizeText
{
    private const double Kilo = 1024;
    private const string Unknown = "unknown";

    private static readonly string[] Units = ["B", "KB", "MB", "GB"];

    public static string Format(long? bytes)
    {
        if (bytes is null)
        {
            return Unknown;
        }

        double value = bytes.Value;
        int unit = 0;

        while (value >= Kilo && unit < Units.Length - 1)
        {
            value /= Kilo;
            unit++;
        }

        string number = unit == 0 ? value.ToString("0", CultureInfo.InvariantCulture) : value.ToString("0.#", CultureInfo.InvariantCulture);
        return $"{number} {Units[unit]}";
    }
}
