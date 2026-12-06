using System.Windows;
using cGitDiff.Stash;

namespace cGitDiff.Tests.Stash;

/// <summary>Where the cover goes, read without any window: rows that touch make one band, a row the stash leaves splits them, and the ring sits in the tallest band.</summary>
public sealed class StashTossCoverShapeTests
{
    private const double Tolerance = 1e-9;
    private const double RowWidth = 300;
    private const double RowHeight = 30;
    private const double Left = 40;

    private static Rect Row(int index)
    {
        return new Rect(Left, index * RowHeight, RowWidth, RowHeight);
    }

    [Fact]
    public void Rows_that_touch_make_one_band_whatever_order_they_come_in()
    {
        IReadOnlyList<Rect> bands = StashTossCoverShape.Bands([Row(2), Row(0), Row(1)]);

        Rect band = Assert.Single(bands);
        Assert.Equal(new Rect(Left, 0, RowWidth, 3 * RowHeight), band);
    }

    [Fact]
    public void A_gap_of_layout_rounding_does_not_split_a_band()
    {
        var below = new Rect(Left, RowHeight + (StashTossCoverShape.TouchingGap / 2), RowWidth, RowHeight);

        Assert.Single(StashTossCoverShape.Bands([Row(0), below]));
    }

    [Fact]
    public void A_row_the_stash_leaves_between_two_rows_stays_uncovered()
    {
        IReadOnlyList<Rect> bands = StashTossCoverShape.Bands([Row(0), Row(2), Row(3)]);

        Assert.Equal([Row(0), Rect.Union(Row(2), Row(3))], bands);
        Assert.Equal(new Rect(Left, 0, RowWidth, 4 * RowHeight), StashTossCoverShape.Bounds(bands));
    }

    [Fact]
    public void The_ring_sits_in_the_middle_of_the_tallest_band()
    {
        IReadOnlyList<Rect> bands = StashTossCoverShape.Bands([Row(0), Row(2), Row(3)]);

        Point center = StashTossCoverShape.RingCenter(bands);

        Assert.Equal(Left + (RowWidth / 2), center.X, Tolerance);
        Assert.Equal(3 * RowHeight, center.Y, Tolerance);
    }

    [Fact]
    public void One_band_has_the_ring_in_its_middle()
    {
        IReadOnlyList<Rect> bands = StashTossCoverShape.Bands([Row(4)]);

        Point center = StashTossCoverShape.RingCenter(bands);

        Assert.Equal(Left + (RowWidth / 2), center.X, Tolerance);
        Assert.Equal((4 * RowHeight) + (RowHeight / 2), center.Y, Tolerance);
    }
}
