namespace cGitDiff.Changes;

/// <summary>A dim hint row that stands in for an empty group.</summary>
public sealed class ChangesPlaceholderItem : ChangesListItem
{
    public ChangesPlaceholderItem(ChangesGroupKind group, string text)
    {
        Group = group;
        Text = text;
    }

    public ChangesGroupKind Group { get; }

    public override bool IsRow => false;

    public override string RowKey => "P|" + Group;

    public override bool HasSameContent(ChangesListItem other)
    {
        return other is ChangesPlaceholderItem placeholder && placeholder.Text == Text;
    }

    public string Text { get; }
}
