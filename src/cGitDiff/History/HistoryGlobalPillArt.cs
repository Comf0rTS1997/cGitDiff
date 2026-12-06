using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>The demo's pill icons as frozen stroke geometries on its 16 unit grid, drawn scaled down to the pill.</summary>
internal static class HistoryGlobalPillArt
{
    public const double GridSize = 16;
    public const double StrokeUnits = 1.25;

    private static readonly Geometry?[] Icons = Build();

    public static Geometry? Of(HistoryGlobalPillIcon icon)
    {
        return Icons[(int)icon];
    }

    private static Geometry?[] Build()
    {
        var icons = new Geometry?[Enum.GetValues<HistoryGlobalPillIcon>().Length];
        icons[(int)HistoryGlobalPillIcon.Check] = Parse("M3 8.5l3 3 7-7");
        icons[(int)HistoryGlobalPillIcon.Close] = Parse("M4 4l8 8M12 4l-8 8");
        icons[(int)HistoryGlobalPillIcon.Tag] = Parse("M2 2.5h5.5L14 9l-5 5-6.5-6.5zM4.3 5.7a.9 .9 0 1 0 1.8 0a.9 .9 0 1 0-1.8 0z");
        icons[(int)HistoryGlobalPillIcon.Cloud] = Parse("M4.5 12.5a3 3 0 0 1-.4-6a4 4 0 0 1 7.7-.9a3.1 3.1 0 0 1 .2 6.9z");
        icons[(int)HistoryGlobalPillIcon.Worktree] = Parse("M2.5 2.5h6a1 1 0 0 1 1 1v4a1 1 0 0 1-1 1h-6a1 1 0 0 1-1-1v-4a1 1 0 0 1 1-1zM6.5 8.5v4a1 1 0 0 0 1 1h6a1 1 0 0 0 1-1v-4a1 1 0 0 0-1-1h-4");
        icons[(int)HistoryGlobalPillIcon.Stash] = Parse("M2.5 6h11v6.5a1 1 0 0 1-1 1h-9a1 1 0 0 1-1-1zM1.5 2.5h13V6h-13zM6.5 8.5h3");
        icons[(int)HistoryGlobalPillIcon.Changes] = Parse("M10.5 2.5l3 3-8 8h-3v-3zM9 4l3 3");
        icons[(int)HistoryGlobalPillIcon.Bisect] = Parse("M8 2v12M5 5 2.5 8 5 11M11 5l2.5 3-2.5 3");
        return icons;
    }

    private static Geometry Parse(string path)
    {
        Geometry geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
