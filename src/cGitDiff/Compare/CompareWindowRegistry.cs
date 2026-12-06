using cGitDiff.Windowing;

namespace cGitDiff.Compare;

/// <summary>Knows which pair each open Compare window shows now, so asking for a pair finds the right window even after the user edited its refs; used on the UI thread only.</summary>
public sealed class CompareWindowRegistry
{
    private readonly Dictionary<string, string> pairByWindow = new(StringComparer.Ordinal);

    /// <summary>Notes a new window that shows the pair and returns the unique key to open it under; the key never changes, whatever the window shows later.</summary>
    public string Add(string pairKey)
    {
        string windowKey = WindowingKeys.Compare(Guid.NewGuid().ToString("N"));
        pairByWindow[windowKey] = pairKey;
        return windowKey;
    }

    /// <summary>Finds the window that shows the pair now.</summary>
    public bool TryFind(string pairKey, out string windowKey)
    {
        foreach ((string key, string pair) in pairByWindow)
        {
            if (string.Equals(pair, pairKey, StringComparison.Ordinal))
            {
                windowKey = key;
                return true;
            }
        }

        windowKey = string.Empty;
        return false;
    }

    /// <summary>Records that the window shows another pair now; a window that is not known is ignored.</summary>
    public void Rekey(string windowKey, string pairKey)
    {
        if (pairByWindow.ContainsKey(windowKey))
        {
            pairByWindow[windowKey] = pairKey;
        }
    }

    public void Remove(string windowKey)
    {
        pairByWindow.Remove(windowKey);
    }
}
