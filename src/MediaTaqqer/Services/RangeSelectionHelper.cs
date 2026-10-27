namespace MediaTaqqer.Services;

/// <summary>
/// Hilfsklasse für Bereichsauswahlen (Shift+Klick) in Listen und Dialogen.
/// </summary>
public static class RangeSelectionHelper
{
    public static void ApplyRangeSelection(
        IReadOnlyList<string> items,
        ISet<string> selectedSet,
        int clickedIndex,
        bool isShiftPressed,
        ref int? anchorIndex,
        ref bool anchorSelectedState)
    {
        if (clickedIndex < 0 || clickedIndex >= items.Count) return;

        var clickedItem = items[clickedIndex];

        if (isShiftPressed && anchorIndex.HasValue && anchorIndex.Value >= 0 && anchorIndex.Value < items.Count)
        {
            int start = Math.Min(anchorIndex.Value, clickedIndex);
            int end = Math.Max(anchorIndex.Value, clickedIndex);

            for (int i = start; i <= end; i++)
            {
                var item = items[i];
                if (anchorSelectedState)
                {
                    selectedSet.Add(item);
                }
                else
                {
                    selectedSet.Remove(item);
                }
            }
        }
        else
        {
            bool newState = !selectedSet.Contains(clickedItem);
            if (newState)
            {
                selectedSet.Add(clickedItem);
            }
            else
            {
                selectedSet.Remove(clickedItem);
            }

            anchorIndex = clickedIndex;
            anchorSelectedState = newState;
        }
    }
}
