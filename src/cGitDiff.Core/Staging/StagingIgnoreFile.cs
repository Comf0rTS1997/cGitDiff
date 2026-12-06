using System.Text;

namespace cGitDiff.Core.Staging;

/// <summary>Appends one pattern to an ignore file, keeping the file's own line endings and never writing a duplicate line.</summary>
internal static class StagingIgnoreFile
{
    private const string WindowsNewLine = "\r\n";
    private const string UnixNewLine = "\n";

    private static readonly UTF8Encoding Utf8 = new(false);

    public static async Task AppendAsync(string path, string pattern, CancellationToken cancellationToken)
    {
        Validate(pattern);
        string? directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string existing = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : string.Empty;

        if (ContainsLine(existing, pattern))
        {
            return;
        }

        string newLine = existing.Contains(WindowsNewLine, StringComparison.Ordinal) ? WindowsNewLine : UnixNewLine;
        bool needsBreak = existing.Length > 0 && !existing.EndsWith('\n');
        string addition = (needsBreak ? newLine : string.Empty) + pattern + newLine;
        await File.AppendAllTextAsync(path, addition, Utf8, cancellationToken).ConfigureAwait(false);
    }

    private static bool ContainsLine(string text, string pattern)
    {
        foreach (string line in text.Split('\n'))
        {
            if (line.TrimEnd('\r') == pattern)
            {
                return true;
            }
        }

        return false;
    }

    private static void Validate(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Contains('\n') || pattern.Contains('\r'))
        {
            throw new ArgumentException("An ignore pattern must be one non-empty line.", nameof(pattern));
        }
    }
}
