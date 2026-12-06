using System.Text;

namespace cGitDiff.Tests.Blame;

/// <summary>Builds a repository with one long file that many commits edited in scattered places, through one fast-import so it takes a second.</summary>
internal static class BlameBigFileRepo
{
    public const string FilePath = "big.txt";
    public const int LineCount = 10_000;
    public const int Commits = 150;
    public const int EditsPerCommit = 15;
    private const int MaxEditLines = 3;
    private const uint LcgMultiplier = 1664525;
    private const uint LcgIncrement = 1013904223;
    private const long FirstCommitTime = 1_700_000_000;
    private const long SecondsPerCommit = 3600;

    public static TempRepo Create()
    {
        TempRepo repo = TempRepo.Init();
        GitResult result = repo.TryGitWithInput(repo.Path, BuildStream(), "fast-import", "--quiet");

        if (result.ExitCode != 0)
        {
            repo.Dispose();
            throw new InvalidOperationException($"fast-import failed: {result.Stderr}");
        }

        repo.Git("reset", "--hard");
        return repo;
    }

    private static byte[] BuildStream()
    {
        string[] lines = [.. Enumerable.Range(1, LineCount).Select(i => $"line {i} written in the first commit")];
        uint seed = 12345;
        using var stream = new MemoryStream();

        for (int commit = 1; commit <= Commits; commit++)
        {
            if (commit > 1)
            {
                Edit(lines, commit, ref seed);
            }

            WriteCommit(stream, commit, lines);
        }

        return stream.ToArray();
    }

    private static void Edit(string[] lines, int commit, ref uint seed)
    {
        for (int edit = 0; edit < EditsPerCommit; edit++)
        {
            seed = unchecked((seed * LcgMultiplier) + LcgIncrement);
            int start = (int)((seed >> 8) % (uint)(LineCount - MaxEditLines));
            int length = 1 + (int)((seed >> 4) % MaxEditLines);

            for (int line = start; line < start + length; line++)
            {
                lines[line] = $"line {line + 1} edited in commit {commit}";
            }
        }
    }

    private static void WriteCommit(MemoryStream stream, int commit, string[] lines)
    {
        byte[] message = Encoding.UTF8.GetBytes($"commit {commit}");
        byte[] content = Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n");
        long time = FirstCommitTime + (commit * SecondsPerCommit);
        Write(stream, $"commit refs/heads/main\nmark :{commit}\ncommitter T <t@e.com> {time} +0000\ndata {message.Length}\n");
        stream.Write(message);
        Write(stream, "\n");

        if (commit > 1)
        {
            Write(stream, $"from :{commit - 1}\n");
        }

        Write(stream, $"M 100644 inline {FilePath}\ndata {content.Length}\n");
        stream.Write(content);
        Write(stream, "\n");
    }

    private static void Write(MemoryStream stream, string text)
    {
        stream.Write(Encoding.UTF8.GetBytes(text));
    }
}
