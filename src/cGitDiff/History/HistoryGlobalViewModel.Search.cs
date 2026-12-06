using cGitDiff.Core.History;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalViewModel
{
    private async Task SearchAfterDelayAsync(string value)
    {
        searchCancellation?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        searchCancellation = cancellation;

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(SearchDelayMilliseconds), time, cancellation.Token);
            await ApplySearchAsync(layout, value, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
    }

    private async Task ApplySearchAsync(HistoryGlobalLayout? target, string value, CancellationToken token)
    {
        if (target is null)
        {
            search = null;
            UpdateHitText();
            return;
        }

        HistoryGlobalSearchResult? result = await Task.Run(() => target.Search(value, token), token);
        token.ThrowIfCancellationRequested();

        if (!ReferenceEquals(target, layout))
        {
            return;
        }

        search = result;
        hitIndex = NoRow;
        target.ApplySearch(result);
        UpdateHitText();
    }

    private void ReapplySearch(HistoryGlobalLayout target)
    {
        if (SearchText.Trim().Length == 0)
        {
            return;
        }

        searchCancellation?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        searchCancellation = cancellation;
        _ = GuardAsync(() => ApplySearchAsync(target, SearchText, cancellation.Token), "Could not search the map");
    }

    private void StepHit(int direction)
    {
        if (IsReplaying || search is not { Count: > 0 } found || layout is null)
        {
            return;
        }

        hitIndex = hitIndex < 0
            ? (direction > 0 ? 0 : found.Count - 1)
            : (hitIndex + direction + found.Count) % found.Count;

        UpdateHitText();
        FocusRow(found.Rows[hitIndex]);
    }

    private void UpdateHitText()
    {
        HasHits = search is { Count: > 0 };

        if (SearchText.Trim().Length == 0 || search is null)
        {
            HitText = string.Empty;
            return;
        }

        if (search.Count == 0)
        {
            HitText = "No matches";
            return;
        }

        HitText = hitIndex >= 0
            ? $"{hitIndex + 1} of {search.Count}"
            : $"{search.Count} match{(search.Count == 1 ? string.Empty : "es")}";
    }
}
