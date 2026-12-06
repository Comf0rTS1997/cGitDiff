using System.Windows;
using System.Windows.Media;

namespace cGitDiff.Stash;

/// <summary>The status bar stash icon as the toss sees it: where its mouth is and how its lid and body move.</summary>
public interface IStashTossBin
{
    /// <summary>The open top of the body in the space of another visual of the same window, or an empty rectangle while the icon has no layout.</summary>
    Rect MouthIn(Visual space);

    void OpenLid();

    /// <summary>Closes the lid with a little settle, and shakes the icon afterwards when asked to.</summary>
    void CloseLid(bool shake);

    void Shake();
}

/// <summary>Keeps the lid open while any ball is in the air and shakes the icon once for every landing.</summary>
public sealed class StashTossBinController : IDisposable
{
    private readonly StashToss toss;
    private readonly Func<IStashTossBin?> findBin;

    public StashTossBinController(StashToss toss, Func<IStashTossBin?> findBin)
    {
        this.toss = toss;
        this.findBin = findBin;
        toss.TookOff += OnTookOff;
        toss.Landed += OnLanded;
        toss.Aborted += OnAborted;
    }

    public void Dispose()
    {
        toss.TookOff -= OnTookOff;
        toss.Landed -= OnLanded;
        toss.Aborted -= OnAborted;
    }

    private void OnTookOff(object? sender, StashTossFlight flight)
    {
        if (toss.AirborneCount == 1)
        {
            findBin()?.OpenLid();
        }
    }

    private void OnLanded(object? sender, StashTossFlight flight)
    {
        if (findBin() is not { } bin)
        {
            return;
        }

        if (toss.AirborneCount == 0)
        {
            bin.CloseLid(true);
            return;
        }

        bin.Shake();
    }

    private void OnAborted(object? sender, StashTossFlight flight)
    {
        if (toss.AirborneCount == 0)
        {
            findBin()?.CloseLid(false);
        }
    }
}
