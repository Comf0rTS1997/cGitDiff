using cGitDiff.Core.Patch;

namespace cGitDiff.Patch;

/// <summary>One file of the patch preview with its added and deleted line counts.</summary>
public sealed class PatchPreviewRow
{
    public PatchPreviewRow(PatchFileChange change)
    {
        Path = change.Path;
        Name = System.IO.Path.GetFileName(change.Path);
        ChangeText = change.IsBinary ? "binary" : $"+{change.Added}  -{change.Deleted}";
    }

    public string Path { get; }

    public string Name { get; }

    public string ChangeText { get; }
}
