namespace cGitDiff.Changes;

/// <summary>A file whose row leaves one of the staged and unstaged groups and lands in the other.</summary>
public sealed record ChangesSlideMove(ChangesFileItem From, ChangesFileItem To)
{
    public string Path => To.Path;
}

/// <summary>Finds the files a refresh moves wholly between the staged and unstaged groups, so a partly staged file stays put.</summary>
public static class ChangesSlideMoves
{
    /// <summary>The moves from the shown rows to the next rows, in the order the next rows list them.</summary>
    public static IReadOnlyList<ChangesSlideMove> Between(IReadOnlyList<ChangesListItem> shown, IReadOnlyList<ChangesListItem> next)
    {
        Sides before = Sides.Of(shown);

        if (before.IsEmpty)
        {
            return [];
        }

        Sides after = Sides.Of(next);
        var moves = new List<ChangesSlideMove>();

        foreach (ChangesListItem item in next)
        {
            if (item is ChangesFileItem file && MoveOf(file, before, after) is { } move)
            {
                moves.Add(move);
            }
        }

        return moves;
    }

    // A path moves only when it left its old group and was not in its new group before.
    private static ChangesSlideMove? MoveOf(ChangesFileItem arrived, Sides before, Sides after)
    {
        if (Sides.OtherOf(arrived.Group) is not { } source)
        {
            return null;
        }

        if (before.In(arrived.Group).ContainsKey(arrived.Path) || after.In(source).ContainsKey(arrived.Path))
        {
            return null;
        }

        return before.In(source).TryGetValue(arrived.Path, out ChangesFileItem? left) ? new ChangesSlideMove(left, arrived) : null;
    }

    /// <summary>The file rows of the staged and unstaged groups by path.</summary>
    private readonly record struct Sides(Dictionary<string, ChangesFileItem> Staged, Dictionary<string, ChangesFileItem> Unstaged)
    {
        public bool IsEmpty => Staged.Count == 0 && Unstaged.Count == 0;

        public static Sides Of(IReadOnlyList<ChangesListItem> items)
        {
            var sides = new Sides(new Dictionary<string, ChangesFileItem>(StringComparer.Ordinal), new Dictionary<string, ChangesFileItem>(StringComparer.Ordinal));

            foreach (ChangesListItem item in items)
            {
                if (item is ChangesFileItem file && OtherOf(file.Group) is not null)
                {
                    sides.In(file.Group)[file.Path] = file;
                }
            }

            return sides;
        }

        public static ChangesGroupKind? OtherOf(ChangesGroupKind group)
        {
            return group switch
            {
                ChangesGroupKind.Staged => ChangesGroupKind.Unstaged,
                ChangesGroupKind.Unstaged => ChangesGroupKind.Staged,
                _ => null,
            };
        }

        public Dictionary<string, ChangesFileItem> In(ChangesGroupKind group)
        {
            return group == ChangesGroupKind.Staged ? Staged : Unstaged;
        }
    }
}
