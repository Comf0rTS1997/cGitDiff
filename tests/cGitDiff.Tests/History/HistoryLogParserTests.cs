using System.Text;
using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryLogParserTests
{
    private const char Sep = (char)HistoryLogFormat.FieldSeparator;
    private const char LegacySep = (char)HistoryLogFormat.LegacyFieldSeparator;
    private static readonly string IdA = new('a', GitObjectId.Sha1HexLength);
    private static readonly string IdB = new('b', GitObjectId.Sha1HexLength);
    private static readonly string IdC = new('c', GitObjectId.Sha1HexLength);
    private static readonly string Sha256Id = new('d', GitObjectId.Sha256HexLength);
    private static readonly string Sha256Parent = new('e', GitObjectId.Sha256HexLength);

    [Fact]
    public void A_plain_commit_is_parsed_into_every_header_field()
    {
        HistoryCommitHeader header = Parse($"{IdA}{Sep}{IdB}{Sep}Ann Author{Sep}ann@example.com{Sep}1700000100{Sep}Carl Committer{Sep}carl@example.com{Sep}1700000200{Sep}Fix the parser");

        Assert.Equal(GitObjectId.Parse(IdA), header.Id);
        Assert.Equal([GitObjectId.Parse(IdB)], header.Parents.ToArray());
        Assert.Equal("Ann Author", header.AuthorName);
        Assert.Equal("ann@example.com", header.AuthorEmail);
        Assert.Equal("Carl Committer", header.CommitterName);
        Assert.Equal("carl@example.com", header.CommitterEmail);
        Assert.Equal(1_700_000_100, header.AuthorTimeUnix);
        Assert.Equal(1_700_000_200, header.CommitterTimeUnix);
        Assert.Equal("Fix the parser", header.Subject);
        Assert.False(header.IsMerge);
    }

    [Fact]
    public void A_root_commit_has_no_parents()
    {
        HistoryCommitHeader header = Parse($"{IdA}{Sep}{Sep}A{Sep}a@x{Sep}1{Sep}A{Sep}a@x{Sep}1{Sep}root");

        Assert.Empty(header.Parents);
    }

    [Fact]
    public void A_merge_keeps_its_parents_in_order()
    {
        HistoryCommitHeader header = Parse($"{IdA}{Sep}{IdB} {IdC}{Sep}A{Sep}a@x{Sep}1{Sep}A{Sep}a@x{Sep}1{Sep}Merge");

        Assert.Equal([GitObjectId.Parse(IdB), GitObjectId.Parse(IdC)], header.Parents.ToArray());
        Assert.True(header.IsMerge);
    }

    [Fact]
    public void An_octopus_merge_keeps_all_parents()
    {
        string parents = string.Join(' ', Enumerable.Range(0, 5).Select(i => new string((char)('a' + i), GitObjectId.Sha1HexLength)));

        HistoryCommitHeader header = Parse($"{IdA}{Sep}{parents}{Sep}A{Sep}a@x{Sep}1{Sep}A{Sep}a@x{Sep}1{Sep}Octopus");

        Assert.Equal(5, header.Parents.Length);
    }

    [Fact]
    public void An_empty_subject_is_an_empty_string()
    {
        HistoryCommitHeader header = Parse($"{IdA}{Sep}{Sep}A{Sep}a@x{Sep}1{Sep}A{Sep}a@x{Sep}1{Sep}");

        Assert.Equal(string.Empty, header.Subject);
    }

    [Fact]
    public void Unicode_names_and_subjects_survive()
    {
        HistoryCommitHeader header = Parse($"{IdA}{Sep}{Sep}Zoë Ångström{Sep}z@x{Sep}1{Sep}李雷{Sep}l@x{Sep}1{Sep}Fix 日本語 ✓");

        Assert.Equal("Zoë Ångström", header.AuthorName);
        Assert.Equal("李雷", header.CommitterName);
        Assert.Equal("Fix 日本語 ✓", header.Subject);
    }

    [Fact]
    public void Sha256_ids_and_parents_are_accepted()
    {
        HistoryCommitHeader header = Parse($"{Sha256Id}{Sep}{Sha256Parent}{Sep}A{Sep}a@x{Sep}1{Sep}A{Sep}a@x{Sep}1{Sep}sha256");

        Assert.Equal(GitObjectId.Sha256ByteLength, header.Id.ByteLength);
        Assert.Equal(GitObjectId.Sha256ByteLength, header.Parents[0].ByteLength);
    }

    [Fact]
    public void Names_and_subjects_that_hold_a_unit_separator_stay_whole()
    {
        HistoryCommitHeader header = Parse($"{IdA}{Sep}{Sep}Ann{LegacySep}Lee{Sep}a@x{Sep}1{Sep}Carl{LegacySep}Roe{Sep}c@x{Sep}2{Sep}one{LegacySep}two");

        Assert.Equal($"Ann{LegacySep}Lee", header.AuthorName);
        Assert.Equal($"Carl{LegacySep}Roe", header.CommitterName);
        Assert.Equal(1, header.AuthorTimeUnix);
        Assert.Equal(2, header.CommitterTimeUnix);
        Assert.Equal($"one{LegacySep}two", header.Subject);
    }

    [Fact]
    public void Output_recorded_with_the_old_unit_separator_still_parses()
    {
        HistoryCommitHeader header = Parse($"{IdA}{LegacySep}{IdB}{LegacySep}Ann{LegacySep}a@x{LegacySep}7{LegacySep}Carl{LegacySep}c@x{LegacySep}8{LegacySep}one{LegacySep}two");

        Assert.Equal([GitObjectId.Parse(IdB)], header.Parents.ToArray());
        Assert.Equal("Ann", header.AuthorName);
        Assert.Equal(8, header.CommitterTimeUnix);
        Assert.Equal($"one{LegacySep}two", header.Subject);
    }

    [Fact]
    public void A_record_that_is_not_a_commit_is_rejected()
    {
        var parser = new HistoryLogParser(new HistoryTextInterner());

        Assert.Null(parser.TryParse(Encoding.UTF8.GetBytes("not a commit")));
        Assert.Null(parser.TryParse([]));
    }

    [Fact]
    public void Names_are_shared_between_commits_of_one_parser()
    {
        var parser = new HistoryLogParser(new HistoryTextInterner());
        byte[] record = Encoding.UTF8.GetBytes($"{IdA}{Sep}{Sep}Ann{Sep}a@x{Sep}1{Sep}Ann{Sep}a@x{Sep}1{Sep}one");
        byte[] other = Encoding.UTF8.GetBytes($"{IdB}{Sep}{Sep}Ann{Sep}a@x{Sep}1{Sep}Ann{Sep}a@x{Sep}1{Sep}two");

        HistoryCommitHeader first = parser.TryParse(record)!;
        HistoryCommitHeader second = parser.TryParse(other)!;

        Assert.Same(first.AuthorName, second.AuthorName);
        Assert.Same(first.AuthorName, first.CommitterName);
        Assert.Same(first.AuthorEmail, second.CommitterEmail);
    }

    [Fact]
    public void Parsing_real_git_output_gives_back_the_commit_graph()
    {
        using TempRepo repo = TempRepo.Init();
        GitObjectId root = repo.CommitFile("a.txt", "1", "root");
        repo.CheckoutNew("side");
        GitObjectId side = repo.CommitFile("b.txt", "2", "side work");
        repo.Checkout("main");
        GitObjectId main = repo.CommitFile("c.txt", "3", "main work");
        repo.Merge("side", true);
        GitObjectId merge = repo.Head;

        GitResult result = repo.TryGit("log", "-z", "--topo-order", HistoryLogFormat.FormatArgument);
        var parser = new HistoryLogParser(new HistoryTextInterner());
        List<HistoryCommitHeader> headers = result.StdoutText.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(text => parser.TryParse(Encoding.UTF8.GetBytes(text))!)
            .ToList();

        Assert.Equal(4, headers.Count);
        Assert.Equal(merge, headers[0].Id);
        Assert.Equal([main, side], headers[0].Parents.ToArray());
        Assert.Equal("root", headers[^1].Subject);
        Assert.Equal(root, headers[^1].Id);
        Assert.Equal("Test User", headers[0].AuthorName);
    }

    private static HistoryCommitHeader Parse(string record)
    {
        var parser = new HistoryLogParser(new HistoryTextInterner());
        return parser.TryParse(Encoding.UTF8.GetBytes(record)) ?? throw new InvalidOperationException("The record did not parse.");
    }
}
