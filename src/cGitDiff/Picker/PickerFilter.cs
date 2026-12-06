namespace cGitDiff.Picker;

/// <summary>Case-insensitive substring filter of picker rows, plus the rule for which row starts selected.</summary>
public static class PickerFilter
{
    public static IReadOnlyList<PickerItem> Apply(IReadOnlyList<PickerRow> rows, string query)
    {
        var text = query.Trim();
        var result = new List<PickerItem>(text.Length == 0 ? rows.Count : 0);
        foreach (var row in rows)
        {
            var at = text.Length == 0 ? PickerItem.NoMatch : row.Label.IndexOf(text, StringComparison.OrdinalIgnoreCase);
            if (text.Length == 0 || at >= 0)
            {
                result.Add(new PickerItem(row, at, text.Length));
                continue;
            }

            if (row.FindText is not null && row.FindText.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(new PickerItem(row, PickerItem.NoMatch, 0));
            }
        }

        return result;
    }

    /// <summary>Keeps the item with the wanted id; otherwise an empty filter picks the current row and a typed one the first match.</summary>
    public static PickerItem? ChooseSelection(IReadOnlyList<PickerItem> items, string query, string? keepId)
    {
        if (items.Count == 0)
        {
            return null;
        }

        if (keepId is not null)
        {
            var kept = items.FirstOrDefault(item => item.Row.Id == keepId);
            if (kept is not null)
            {
                return kept;
            }
        }

        var current = query.Trim().Length == 0 ? items.FirstOrDefault(item => item.Row.IsCurrent) : null;
        return current ?? items[0];
    }
}
