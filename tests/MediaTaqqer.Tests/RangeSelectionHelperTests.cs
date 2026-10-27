using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class RangeSelectionHelperTests
{
    private readonly List<string> _sampleItems =
    [
        "Folder 1",
        "Folder 2",
        "Folder 3",
        "Folder 4",
        "Folder 5",
        "Folder 6",
        "Folder 7"
    ];

    [Fact]
    public void ApplyRangeSelection_SingleClick_SelectsItemAndSetsAnchor()
    {
        var selected = new HashSet<string>();
        int? anchorIndex = null;
        bool anchorState = true;

        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 2, false, ref anchorIndex, ref anchorState);

        Assert.Single(selected);
        Assert.Contains("Folder 3", selected);
        Assert.Equal(2, anchorIndex);
        Assert.True(anchorState);
    }

    [Fact]
    public void ApplyRangeSelection_SingleClickOnSelectedItem_DeselectsItem()
    {
        var selected = new HashSet<string> { "Folder 3" };
        int? anchorIndex = 2;
        bool anchorState = true;

        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 2, false, ref anchorIndex, ref anchorState);

        Assert.Empty(selected);
        Assert.Equal(2, anchorIndex);
        Assert.False(anchorState);
    }

    [Fact]
    public void ApplyRangeSelection_ShiftClickForward_SelectsRangeFromOneToFive()
    {
        var selected = new HashSet<string>();
        int? anchorIndex = null;
        bool anchorState = true;

        // Klick auf Ordner 1 (Index 0)
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 0, false, ref anchorIndex, ref anchorState);

        // Umschalten (Shift) + Klick auf Ordner 5 (Index 4)
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 4, true, ref anchorIndex, ref anchorState);

        Assert.Equal(5, selected.Count);
        Assert.Contains("Folder 1", selected);
        Assert.Contains("Folder 2", selected);
        Assert.Contains("Folder 3", selected);
        Assert.Contains("Folder 4", selected);
        Assert.Contains("Folder 5", selected);
    }

    [Fact]
    public void ApplyRangeSelection_ShiftClickBackward_SelectsRange()
    {
        var selected = new HashSet<string>();
        int? anchorIndex = null;
        bool anchorState = true;

        // Klick auf Ordner 5 (Index 4)
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 4, false, ref anchorIndex, ref anchorState);

        // Umschalten (Shift) + Klick auf Ordner 2 (Index 1)
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 1, true, ref anchorIndex, ref anchorState);

        Assert.Equal(4, selected.Count);
        Assert.Contains("Folder 2", selected);
        Assert.Contains("Folder 3", selected);
        Assert.Contains("Folder 4", selected);
        Assert.Contains("Folder 5", selected);
    }

    [Fact]
    public void ApplyRangeSelection_ShiftClickDeselect_RemovesRange()
    {
        var selected = new HashSet<string>(_sampleItems);
        int? anchorIndex = null;
        bool anchorState = true;

        // Klick auf Ordner 2 zum Abwählen (Index 1)
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 1, false, ref anchorIndex, ref anchorState);

        // Shift + Klick auf Ordner 4 (Index 3) -> Ordner 2 bis 4 abwählen
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 3, true, ref anchorIndex, ref anchorState);

        Assert.Equal(4, selected.Count);
        Assert.DoesNotContain("Folder 2", selected);
        Assert.DoesNotContain("Folder 3", selected);
        Assert.DoesNotContain("Folder 4", selected);
        Assert.Contains("Folder 1", selected);
        Assert.Contains("Folder 5", selected);
        Assert.Contains("Folder 6", selected);
        Assert.Contains("Folder 7", selected);
    }

    [Fact]
    public void ApplyRangeSelection_ShiftWithoutPriorAnchor_SelectsSingle()
    {
        var selected = new HashSet<string>();
        int? anchorIndex = null;
        bool anchorState = true;

        // Shift gedrückt, aber noch kein Anker gesetzt
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 3, true, ref anchorIndex, ref anchorState);

        Assert.Single(selected);
        Assert.Contains("Folder 4", selected);
        Assert.Equal(3, anchorIndex);
    }

    [Fact]
    public void ApplyRangeSelection_InvalidIndex_DoesNothing()
    {
        var selected = new HashSet<string>();
        int? anchorIndex = null;
        bool anchorState = true;

        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, -1, false, ref anchorIndex, ref anchorState);
        RangeSelectionHelper.ApplyRangeSelection(_sampleItems, selected, 99, false, ref anchorIndex, ref anchorState);

        Assert.Empty(selected);
        Assert.Null(anchorIndex);
    }
}
