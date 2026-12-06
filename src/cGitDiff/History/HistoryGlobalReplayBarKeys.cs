using System.Windows.Input;

namespace cGitDiff.History;

/// <summary>What the arrow and page keys do on the replay position bar: arrows step one commit, page keys step a tenth of the span.</summary>
internal static class HistoryGlobalReplayBarKeys
{
    private const int Forward = 1;
    private const int Backward = -1;

    /// <summary>Applies the key to the replay; false when the key means nothing to the bar.</summary>
    internal static bool TryApply(Key key, HistoryGlobalReplayViewModel replay)
    {
        switch (key)
        {
            case Key.Right or Key.Up:
                replay.Step(Forward);
                return true;
            case Key.Left or Key.Down:
                replay.Step(Backward);
                return true;
            case Key.PageUp:
                replay.PageStep(Forward);
                return true;
            case Key.PageDown:
                replay.PageStep(Backward);
                return true;
            default:
                return false;
        }
    }
}
