using System.Text;
using System.Text.Unicode;

namespace cGitDiff.Core.Diff;

/// <summary>Decodes git output as UTF-8 and reports bytes that were not valid, which show as replacement characters.</summary>
internal static class DiffText
{
    public static string Decode(ReadOnlySpan<byte> bytes, ref bool hasInvalid)
    {
        if (!Utf8.IsValid(bytes))
        {
            hasInvalid = true;
        }

        return Encoding.UTF8.GetString(bytes);
    }

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        return Encoding.UTF8.GetString(bytes);
    }
}
