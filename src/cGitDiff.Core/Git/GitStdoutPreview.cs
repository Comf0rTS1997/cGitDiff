using System.Text;

namespace cGitDiff.Core.Git;

/// <summary>Collects the first bytes of a command's stdout for the command log.</summary>
internal sealed class GitStdoutPreview
{
    private const byte NulByte = 0;
    private const byte LineFeedByte = (byte)'\n';

    private readonly MemoryStream bytes = new();
    private readonly GitDelimiter delimiter;

    public GitStdoutPreview(GitDelimiter delimiter)
    {
        this.delimiter = delimiter;
    }

    public bool Truncated { get; private set; }

    public void Append(ReadOnlySpan<byte> record)
    {
        if (Truncated)
        {
            return;
        }

        int room = GitCommandLog.StdoutPreviewLimit - (int)bytes.Length;
        bytes.Write(record[..Math.Min(room, record.Length)]);

        if (record.Length >= room)
        {
            Truncated = true;
            return;
        }

        AppendDelimiter();
    }

    public override string ToString()
    {
        return Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length);
    }

    public static GitStdoutPreview FromResult(ReadOnlySpan<byte> stdout)
    {
        var preview = new GitStdoutPreview(GitDelimiter.None);
        preview.Append(stdout);
        return preview;
    }

    private void AppendDelimiter()
    {
        switch (delimiter)
        {
            case GitDelimiter.Nul:
                bytes.WriteByte(NulByte);
                break;
            case GitDelimiter.LineFeed:
                bytes.WriteByte(LineFeedByte);
                break;
        }
    }
}
