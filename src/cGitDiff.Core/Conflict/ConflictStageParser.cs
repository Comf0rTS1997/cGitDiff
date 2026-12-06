using cGitDiff.Core.Status;

namespace cGitDiff.Core.Conflict;

/// <summary>Reads `git ls-files -u -z` output and names the conflict each path is in from the stages it has.</summary>
public static class ConflictStageParser
{
    public const int BaseStage = 1;
    public const int OursStage = 2;
    public const int TheirsStage = 3;

    private const char TabSeparator = '\t';
    private const char FieldSeparator = ' ';
    private const int ModeFieldIndex = 0;
    private const int IdFieldIndex = 1;
    private const int StageFieldIndex = 2;
    private const int FieldCount = 3;
    private const string GitlinkMode = "160000";

    /// <summary>The stages present per path, in the order git listed the paths.</summary>
    public static IReadOnlyList<KeyValuePair<string, ConflictStageInfo>> Parse(string output)
    {
        var order = new List<string>();
        var infos = new Dictionary<string, ConflictStageInfo>(StringComparer.Ordinal);

        foreach (var record in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = record.IndexOf(TabSeparator);
            var fields = tab < 0 ? [] : record[..tab].Split(FieldSeparator);

            if (fields.Length != FieldCount || !int.TryParse(fields[StageFieldIndex], out var stage))
            {
                throw new InvalidDataException($"git ls-files returned an unexpected record: '{record}'.");
            }

            var path = record[(tab + 1)..];

            if (!infos.TryGetValue(path, out var known))
            {
                order.Add(path);
                known = ConflictStageInfo.Empty;
            }

            infos[path] = known.With(stage, fields[IdFieldIndex], fields[ModeFieldIndex] == GitlinkMode);
        }

        return order.Select(path => new KeyValuePair<string, ConflictStageInfo>(path, infos[path])).ToList();
    }

    public static StatusConflictKind KindOf(ConflictStages stages)
    {
        return stages switch
        {
            ConflictStages.Base | ConflictStages.Ours | ConflictStages.Theirs => StatusConflictKind.BothModified,
            ConflictStages.Ours | ConflictStages.Theirs => StatusConflictKind.BothAdded,
            ConflictStages.Base | ConflictStages.Theirs => StatusConflictKind.DeletedByUs,
            ConflictStages.Base | ConflictStages.Ours => StatusConflictKind.DeletedByThem,
            ConflictStages.Ours => StatusConflictKind.AddedByUs,
            ConflictStages.Theirs => StatusConflictKind.AddedByThem,
            ConflictStages.Base => StatusConflictKind.BothDeleted,
            _ => StatusConflictKind.None,
        };
    }
}
