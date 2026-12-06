namespace cGitDiff.Core.Bisect;

/// <summary>The words a bisect uses for its two sides, normally good and bad.</summary>
public sealed record BisectTerms(string Good, string Bad)
{
    public const string SkipTerm = "skip";

    private const string DefaultGood = "good";
    private const string DefaultBad = "bad";

    public static BisectTerms Default { get; } = new(DefaultGood, DefaultBad);

    public string TermOf(BisectVerdict verdict)
    {
        return verdict switch
        {
            BisectVerdict.Good => Good,
            BisectVerdict.Bad => Bad,
            _ => SkipTerm,
        };
    }
}
