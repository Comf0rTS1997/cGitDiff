namespace cGitDiff.Changes;

/// <summary>Joins and splits a commit message: the first line is the summary, a blank line separates the description.</summary>
public static class ChangesCommitMessage
{
    private const char LineFeed = '\n';
    private const char CarriageReturn = '\r';
    private const string Blank = "\n\n";

    public static string Compose(string summary, string description)
    {
        string head = summary.Trim();
        string body = description.Trim();
        return body.Length == 0 ? head : head + Blank + body;
    }

    public static (string Summary, string Description) Split(string message)
    {
        string normalized = message.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(LineFeed, CarriageReturn);
        int firstBreak = normalized.IndexOf(LineFeed);

        if (firstBreak < 0)
        {
            return (normalized.Trim(), string.Empty);
        }

        return (normalized[..firstBreak].Trim(), normalized[(firstBreak + 1)..].Trim(LineFeed, CarriageReturn, ' ', '\t'));
    }
}
