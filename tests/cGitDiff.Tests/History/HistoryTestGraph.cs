using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

/// <summary>Builds commit headers for hand-made graphs, newest first, with ids derived from the commit names.</summary>
public sealed class HistoryTestGraph
{
    private const long BaseTime = 1_700_000_000;
    private const string Author = "Test User";
    private const string Email = "test@example.com";

    private readonly List<HistoryCommitHeader> commits = [];

    public IReadOnlyList<HistoryCommitHeader> Commits => commits;

    /// <summary>A straight line of commits named c0 (newest) to c{count-1} (the root).</summary>
    public static IReadOnlyList<HistoryCommitHeader> Linear(int count)
    {
        var graph = new HistoryTestGraph();

        for (int i = 0; i < count; i++)
        {
            graph.Add($"c{i}", i + 1 < count ? [$"c{i + 1}"] : []);
        }

        return graph.Commits;
    }

    public static GitObjectId IdOf(string name)
    {
        return GitObjectId.FromBytes(SHA1.HashData(Encoding.UTF8.GetBytes(name)));
    }

    public HistoryTestGraph Fill(IEnumerable<HistoryCommitHeader> headers)
    {
        commits.AddRange(headers);
        return this;
    }

    public HistoryTestGraph Add(string name, params string[] parents)
    {
        ImmutableArray<GitObjectId> parentIds = [.. parents.Select(IdOf)];
        long time = BaseTime - commits.Count;
        commits.Add(new HistoryCommitHeader(IdOf(name), parentIds, Author, Email, Author, Email, time, time, name));
        return this;
    }

    public HistoryCommitStore ToStore()
    {
        var store = new HistoryCommitStore();
        store.Append(commits.ToArray());
        return store;
    }

    public HistoryGraphLayout Layout(HistoryGraphLayoutOptions options)
    {
        HistoryCommitStore store = ToStore();
        var layout = new HistoryGraphLayout(options);
        layout.Extend(store);
        return layout;
    }
}
