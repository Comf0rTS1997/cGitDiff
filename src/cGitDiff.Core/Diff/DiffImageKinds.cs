namespace cGitDiff.Core.Diff;

/// <summary>Knows which file names are images a viewer can draw.</summary>
public static class DiffImageKinds
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".tif", ".tiff", ".webp",
    };

    public static bool IsImage(string path)
    {
        return Extensions.Contains(Path.GetExtension(path));
    }
}
