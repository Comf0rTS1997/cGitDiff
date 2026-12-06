namespace cGitDiff.Core.Blame;

/// <summary>The chunks that arrived since the last batch; the stream sends about BatchSize of them at a time.</summary>
public sealed record BlameBatch(IReadOnlyList<BlameChunk> Chunks, bool IsLast)
{
    public const int BatchSize = 200;
}
