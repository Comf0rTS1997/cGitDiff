using System.Windows;
using System.Windows.Controls;

namespace cGitDiff.Stash;

/// <summary>One stash in the overlay before its toss: its rows as they looked when it started, and the cover over them while git works.</summary>
internal sealed class StashTossWaitView : IDisposable
{
    // Above every flight, so a cover that fades out unveils the rows already crumpling under it.
    private const int CoverLayer = 1;

    private readonly StashTossFlight flight;
    private readonly StashTossWait wait;
    private readonly IReadOnlyList<StashTossTile> tiles;
    private readonly Canvas overlay;
    private StashTossCover? cover;
    private bool isHandedOver;

    /// <summary>Takes the rows photographed at the start; without fades the cover shows and goes at once.</summary>
    public StashTossWaitView(StashTossFlight flight, IReadOnlyList<StashTossTile> tiles, Canvas overlay, bool fades)
    {
        this.flight = flight;
        this.tiles = tiles;
        this.overlay = overlay;
        wait = new StashTossWait(tiles.Count > 0, fades);
    }

    public StashTossFlight Flight => flight;

    public StashTossWait Wait => wait;

    public IReadOnlyList<StashTossTile> Tiles => tiles;

    public StashTossCover? Cover => cover;

    public bool IsDone => wait.IsDone;

    /// <summary>Steps the wait, shows and fades the cover, and says when the stash has worked and its toss may start.</summary>
    public StashTossWaitStep Advance(double seconds)
    {
        StashTossWaitStep step = wait.Advance(seconds, flight.Outcome);

        if (step.HasFlag(StashTossWaitStep.CoverShown))
        {
            ShowCover();
        }

        if (cover is not null)
        {
            cover.Opacity = wait.CoverOpacity;
        }

        if (step.HasFlag(StashTossWaitStep.CoverGone))
        {
            RemoveCover();
        }

        return step;
    }

    /// <summary>Hands the flight to the toss, with the rows where they were when the stash started.</summary>
    public StashTossFlightView Launch(Rect mouth)
    {
        StashTossFlightView view = StashTossFlightView.Create(flight, tiles, overlay, mouth);
        isHandedOver = true;
        return view;
    }

    public void Dispose()
    {
        RemoveCover();

        if (!isHandedOver)
        {
            flight.Abandon();
        }
    }

    private void ShowCover()
    {
        var shown = new StashTossCover { Opacity = 0 };
        shown.Cover(tiles, overlay);
        Panel.SetZIndex(shown, CoverLayer);
        overlay.Children.Add(shown);
        cover = shown;
    }

    private void RemoveCover()
    {
        if (cover is null)
        {
            return;
        }

        // Leaving the tree hides the ring, which pauses and rewinds its endless spin.
        overlay.Children.Remove(cover);
        cover = null;
    }
}
