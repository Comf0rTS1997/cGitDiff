namespace cGitDiff.History;

/// <summary>Where the replay of the Global map stands.</summary>
public enum HistoryGlobalReplayState
{
    Closed,
    Preparing,
    Playing,
    Paused,
    Ended,
}
