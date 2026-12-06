using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryLogArgumentsTests
{
    private static readonly IReadOnlyList<GitObjectId> NoWorktreeHeads = [];

    [Fact]
    public void The_head_scope_logs_head_in_topo_order_with_the_shared_format()
    {
        IReadOnlyList<string> args = Build(new HistoryLogQuery());

        Assert.Equal("log", args[0]);
        Assert.Contains("-z", args);
        Assert.Contains(HistoryLogFormat.FormatArgument, args);
        Assert.Contains("--topo-order", args);
        Assert.Equal(["HEAD", "--"], args.Skip(args.Count - 2).ToArray());
    }

    [Theory]
    [InlineData(HistoryLogScope.Head)]
    [InlineData(HistoryLogScope.AllRefs)]
    public void Every_log_hides_signature_lines_ends_the_revisions_and_skips_a_missing_head(HistoryLogScope scope)
    {
        IReadOnlyList<string> args = Build(new HistoryLogQuery { Scope = scope });

        Assert.Contains("--no-show-signature", args);
        Assert.Contains("--ignore-missing", args);
        Assert.Equal("--", args[^1]);
        Assert.True(args.ToList().IndexOf("--ignore-missing") < args.ToList().IndexOf("HEAD"));
    }

    [Fact]
    public void All_refs_lists_branches_remotes_tags_and_head_plus_detached_worktrees()
    {
        GitObjectId detached = HistoryTestGraph.IdOf("detached");

        IReadOnlyList<string> args = HistoryLogArguments.Build(new HistoryLogQuery { Scope = HistoryLogScope.AllRefs }, [detached]);

        Assert.Equal(["--branches", "--remotes", "--tags", "HEAD", detached.ToString(), "--"], args.Skip(args.Count - 6).ToArray());
    }

    [Fact]
    public void Stashes_are_added_only_when_asked_for()
    {
        Assert.DoesNotContain("--glob=refs/stas[h]", Build(new HistoryLogQuery { Scope = HistoryLogScope.AllRefs }));
        Assert.Contains("--glob=refs/stas[h]", Build(new HistoryLogQuery { Scope = HistoryLogScope.AllRefs, IncludeStashes = true }));
    }

    [Fact]
    public void All_refs_adds_the_extra_tips_after_the_refs_and_never_the_reflog()
    {
        GitObjectId detached = HistoryTestGraph.IdOf("detached");
        GitObjectId tip = HistoryTestGraph.IdOf("lost");

        IReadOnlyList<string> args = HistoryLogArguments.Build(new HistoryLogQuery { Scope = HistoryLogScope.AllRefs, Refs = [tip.ToString()] }, [detached]);

        Assert.Equal(["HEAD", detached.ToString(), tip.ToString(), "--"], args.Skip(args.Count - 4).ToArray());
        Assert.DoesNotContain("--reflog", args);
    }

    [Fact]
    public void Explicit_refs_are_listed_and_can_hide_everything_a_ref_reaches()
    {
        IReadOnlyList<string> args = Build(new HistoryLogQuery { Scope = HistoryLogScope.Refs, Refs = ["abc", "def"], ExcludeAllRefs = true });

        Assert.Equal(["abc", "def", "--not", "--all", "--"], args.Skip(args.Count - 5).ToArray());
    }

    [Fact]
    public void A_refs_query_without_refs_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Build(new HistoryLogQuery { Scope = HistoryLogScope.Refs }));
    }

    [Fact]
    public void Filters_become_git_options_and_drop_the_topo_order()
    {
        IReadOnlyList<string> args = Build(new HistoryLogQuery { Grep = "fix", Author = "ann", PickaxeText = "needle", Path = "src/a.cs", FollowRenames = true });

        Assert.Contains("--grep=fix", args);
        Assert.Contains("--author=ann", args);
        Assert.Contains("-Sneedle", args);
        Assert.Contains("--regexp-ignore-case", args);
        Assert.Contains("--fixed-strings", args);
        Assert.Contains("--follow", args);
        Assert.DoesNotContain("--topo-order", args);
        Assert.Equal(["--", "src/a.cs"], args.Skip(args.Count - 2).ToArray());
    }

    [Fact]
    public void Skip_max_count_and_since_are_passed_to_git()
    {
        IReadOnlyList<string> args = Build(new HistoryLogQuery { Skip = 500, MaxCount = 100, Since = new DateTimeOffset(2024, 3, 1, 12, 30, 0, TimeSpan.Zero) });

        Assert.Contains("--skip=500", args);
        Assert.Contains("--max-count=100", args);
        Assert.Contains("--since=2024-03-01T12:30:00+00:00", args);
    }

    [Fact]
    public void Text_that_looks_like_an_option_stays_inside_one_argument()
    {
        IReadOnlyList<string> args = Build(new HistoryLogQuery { Grep = "--all", PickaxeText = "--not" });

        Assert.Contains("--grep=--all", args);
        Assert.Contains("-S--not", args);
        Assert.DoesNotContain("--all", args);
    }

    private static IReadOnlyList<string> Build(HistoryLogQuery query)
    {
        return HistoryLogArguments.Build(query, NoWorktreeHeads);
    }
}
