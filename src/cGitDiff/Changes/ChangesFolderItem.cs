namespace cGitDiff.Changes;

/// <summary>A folder row of the tree layout; collapsing it hides the rows below it.</summary>
public sealed class ChangesFolderItem : ChangesListItem
{
    private const string KeySeparator = "|";
    private const string RootName = "(root)";

    public ChangesFolderItem(ChangesGroupKind group, string path, int depth, bool isExpanded)
    {
        Group = group;
        Key = KeyOf(group, path);
        RowKey = "D|" + Key;
        Path = path;
        Name = path.Length == 0 ? RootName : path;
        Depth = depth;
        IsExpanded = isExpanded;
    }

    public ChangesGroupKind Group { get; }

    public string Path { get; }

    public string Name { get; }

    public int Depth { get; }

    public bool IsExpanded { get; }

    public override double IndentWidth => Depth * IndentStep;

    public override bool IsFolder => true;

    public override string RowKey { get; }

    public override bool HasSameContent(ChangesListItem other)
    {
        return other is ChangesFolderItem folder && folder.Name == Name && folder.Depth == Depth && folder.IsExpanded == IsExpanded;
    }

    public string Key { get; }

    public static string KeyOf(ChangesGroupKind group, string folderPath)
    {
        return group + KeySeparator + folderPath;
    }
}
