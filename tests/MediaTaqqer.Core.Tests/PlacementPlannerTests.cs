using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Placement;

namespace MediaTaqqer.Core.Tests;

public sealed class PlacementPlannerTests
{
    private const long GB = 1024L * 1024 * 1024;
    private static readonly StorageReserve Reserve = new(20 * GB, 0);

    /// <summary>„Serien 1“ hat 400 GB von 4 TB frei, „Serien 2“ 900 GB von 8 TB.</summary>
    private static readonly StorageTarget First = Disk("1", 400, 4000);
    private static readonly StorageTarget Second = Disk("2", 900, 8000);

    private static StorageTarget Disk(string name, long? freeGb, long? totalGb = null, string? id = null) =>
        new($"/media/platte{name}/serien", $"Serien {name}", new Volume($"/media/platte{name}", id ?? name, freeGb * GB, totalGb * GB));

    private static PlacementRequest Request(string title, long gigabytes, PlacementStrategy strategy, params StorageTarget[] targets) =>
        new(title, title, [new PlacementFile(gigabytes * GB)], IsSure: true, strategy, targets.Length > 0 ? targets : [First, Second]);

    private static PlacementDecision Place(PlacementRequest request, SpaceBudget? budget = null) => PlacementPlanner.Place(request, budget ?? new SpaceBudget(), Reserve);

    private static List<PlacementDecision> PlaceAll(SpaceBudget budget, params PlacementRequest[] requests) =>
        PlacementPlanner.Order(requests).Select(r => PlacementPlanner.Place(r, budget, Reserve)).ToList();

    /// <summary>Die Abnahme: das Beispiel aus Plan 03, Abschnitt 3.3, mit 20 GB Reserve.</summary>
    [Theory]
    [InlineData(PlacementStrategy.MostFreeSpace, "2 2 1", 200, 350)]
    [InlineData(PlacementStrategy.MostFreePercent, "2 1 2", 150, 400)]
    [InlineData(PlacementStrategy.ListOrder, "1 2 2", 100, 450)]
    [InlineData(PlacementStrategy.Ask, "2 2 1", 200, 350)]
    public void Example_OfThePlan(PlacementStrategy strategy, string disks, long firstLeft, long secondLeft)
    {
        var budget = new SpaceBudget();

        var placements = PlaceAll(budget, Request("C", 200, strategy), Request("A", 300, strategy), Request("B", 250, strategy));

        Assert.Equal(disks, string.Join(' ', placements.Select(p => p.Target.Name[^1])));
        Assert.Equal((firstLeft * GB, secondLeft * GB), (budget.GetRemaining(First.Volume)!.Value, budget.GetRemaining(Second.Volume)!.Value));
        Assert.All(placements, p => Assert.Equal(strategy == PlacementStrategy.Ask ? ImportLevel.Check : null, p.Issue?.Level));
    }

    [Theory]
    [InlineData(PlacementStrategy.MostFreeSpace, "Neu auf Serien 2, dort ist am meisten frei (900 GB)")]
    [InlineData(PlacementStrategy.MostFreePercent, "Neu auf Serien 2, dort ist anteilig am meisten frei (11 %)")]
    [InlineData(PlacementStrategy.ListOrder, "Neu auf Serien 1, der erste Zielordner mit genug Platz")]
    public void Reason_SaysWhy(PlacementStrategy strategy, string expected)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        try
        {
            Assert.Equal(expected, Place(Request("A", 100, strategy)).Reason);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData(PlacementStrategy.MostFreeSpace)]
    [InlineData(PlacementStrategy.MostFreePercent)]
    [InlineData(PlacementStrategy.ListOrder)]
    public void Tie_IsDecidedByTheOrderOfTheList(PlacementStrategy strategy)
    {
        var placement = Place(Request("A", 10, strategy, Disk("2", 500, 1000), Disk("1", 500, 1000)));

        Assert.Equal("Serien 2", placement.Target.Name);
    }

    [Fact]
    public void OnlyOneDiskWithRoom_IsSaidSo()
    {
        var placement = Place(Request("A", 500, PlacementStrategy.MostFreeSpace));

        Assert.Equal(("Serien 2", "Neu auf Serien 2, nur dieser Zielordner kommt in Frage"), (placement.Target.Name, placement.Reason));
    }

    [Fact]
    public void TitleThatFitsNowhere_IsBlockedAndNeverSplit()
    {
        var budget = new SpaceBudget();

        var placement = Place(Request("A", 1000, PlacementStrategy.MostFreeSpace), budget);

        Assert.Equal((ImportLevel.Blocked, "Serien 2"), (placement.Issue!.Level, placement.Target.Name));
        Assert.Contains("„A“ passt auf keinen Zielordner. Am wenigsten fehlt auf Serien 2: 120 GB.", placement.Issue.Message);
        Assert.Equal(900 * GB, budget.GetRemaining(Second.Volume)); // nichts gebucht
    }

    [Fact]
    public void TitleThatFitsOnlyAlone_NeedsConfirmationAndBooksNothing()
    {
        var budget = new SpaceBudget();

        var placements = PlaceAll(budget, Request("A", 800, PlacementStrategy.MostFreeSpace), Request("B", 600, PlacementStrategy.MostFreeSpace),
            Request("C", 100, PlacementStrategy.MostFreeSpace));

        Assert.Equal([null, ImportLevel.Check, null], placements.Select(p => p.Issue?.Level));
        Assert.Contains("nur, wenn anderes liegen bleibt", placements[1].Issue!.Message);
        // Das kleinere C bekommt trotzdem seinen Platz
        Assert.Equal((300 * GB, 100 * GB), (budget.GetRemaining(First.Volume)!.Value, budget.GetRemaining(Second.Volume)!.Value));
    }

    [Theory]
    [InlineData(20, 0, 381, false)]
    [InlineData(20, 0, 380, true)]
    [InlineData(0, 5, 201, false)] // 5 % von 4 TB sind 200 GB
    [InlineData(0, 5, 200, true)]
    [InlineData(300, 5, 101, false)] // der größere Wert gilt
    public void Reserve_IsTheLargerOfBoth(long gigabytes, int percent, long size, bool fits)
    {
        var request = Request("A", size, PlacementStrategy.ListOrder, First, Disk("2", 0, 8000));

        var placement = PlacementPlanner.Place(request, new SpaceBudget(), new StorageReserve(gigabytes * GB, percent));

        Assert.Equal(fits, placement.Issue == null);
    }

    [Fact]
    public void Reserve_OnlyAppliesWhenThereIsSomethingToChoose()
    {
        var alone = Place(Request("A", 399, PlacementStrategy.MostFreeSpace, First));

        Assert.True(alone is { Issue: null, Reason: null }, alone.Issue?.Message);
        // Die feste Untergrenze bleibt
        Assert.Equal(ImportLevel.Blocked, Place(Request("A", 400, PlacementStrategy.MostFreeSpace, First)).Issue!.Level);
    }

    [Fact]
    public void FoldersOnTheSameStorage_ShareOneAccount()
    {
        var budget = new SpaceBudget();
        var first = Disk("1", 500, 1000, id: "gemeinsam");
        var second = Disk("2", 500, 1000, id: "gemeinsam");

        var placements = PlaceAll(budget, Request("A", 300, PlacementStrategy.MostFreeSpace, first, second),
            Request("B", 300, PlacementStrategy.MostFreeSpace, first, second));

        Assert.Equal([null, ImportLevel.Check], placements.Select(p => p.Issue?.Level));
        Assert.Equal(200 * GB, budget.GetRemaining(second.Volume));
    }

    [Fact]
    public void UnknownSpace_IsOnlyUsedWhenNothingKnownFits()
    {
        var unknown = Disk("3", null);

        var placement = Place(Request("A", 100, PlacementStrategy.ListOrder, unknown, First));
        Assert.Equal(("Serien 1", null), (placement.Target.Name, placement.Issue));

        placement = Place(Request("A", 500, PlacementStrategy.MostFreeSpace, First, unknown));
        Assert.Equal(("Serien 3", ImportLevel.Check), (placement.Target.Name, placement.Issue!.Level));
        Assert.Contains("ließ sich nicht ermitteln", placement.Issue.Message);

        // Gibt es nichts zu wählen, ist auch nichts zu fragen
        Assert.Null(Place(Request("A", 500, PlacementStrategy.Ask, unknown)).Issue);
    }

    [Fact]
    public void MovingWithinADrive_CostsNothing()
    {
        var budget = new SpaceBudget();
        var full = Disk("1", 0, 4000);
        var request = Request("A", 100, PlacementStrategy.ListOrder, full, Second) with { Files = [new PlacementFile(100 * GB, "/media/platte1")] };

        Assert.Equal(("Serien 1", null), (Place(request, budget).Target.Name, Place(request, budget).Issue));
        Assert.Equal(0, budget.GetRemaining(full.Volume));
    }

    [Fact]
    public void Hardlink_StaysOnTheDriveOfTheInbox()
    {
        var request = Request("A", 100, PlacementStrategy.MostFreeSpace) with
        {
            Files = [new PlacementFile(100 * GB, "/media/platte1")],
            RequiredMount = "/media/platte1"
        };

        Assert.Equal("Serien 1", Place(request).Target.Name);
    }

    [Fact]
    public void ChosenFolder_MayUseTheReserve_ButNotMoreThanThereIs()
    {
        var request = Request("A", 390, PlacementStrategy.MostFreeSpace) with { Wish = First.Path };

        var placement = Place(request);
        Assert.Equal(("Serien 1", "Von dir gewählt", null), (placement.Target.Name, placement.Reason, placement.Issue));

        placement = Place(request with { Files = [new PlacementFile(500 * GB)] });
        Assert.Equal((ImportLevel.Blocked, "Serien 1"), (placement.Issue!.Level, placement.Target.Name));
    }

    [Fact]
    public void UnavailableFoldersAreNeverChosen_ReadOnlyOnesOnlyWithoutAnAlternative()
    {
        var missing = Second with { IsAvailable = false };
        var readOnly = Disk("3", 2000, 4000) with { IsWritable = false };

        Assert.Equal("Serien 1", Place(Request("A", 10, PlacementStrategy.MostFreeSpace, missing, readOnly, First)).Target.Name);
        Assert.Equal("Serien 3", Place(Request("A", 10, PlacementStrategy.MostFreeSpace, missing, readOnly)).Target.Name);
        Assert.Throws<ArgumentException>(() => Place(Request("A", 10, PlacementStrategy.MostFreeSpace, missing)));
    }

    [Fact]
    public void Order_PutsSureAndLargeTitlesFirst_WhateverTheInputOrderWas()
    {
        var requests = new[]
        {
            Request("unsicher", 500, PlacementStrategy.MostFreeSpace) with { IsSure = false },
            Request("b", 100, PlacementStrategy.MostFreeSpace),
            Request("a", 100, PlacementStrategy.MostFreeSpace),
            Request("groß", 300, PlacementStrategy.MostFreeSpace)
        };

        foreach (var input in new[] { requests, requests.Reverse().ToArray() })
        {
            Assert.Equal(["groß", "a", "b", "unsicher"], PlacementPlanner.Order(input).Select(r => r.DisplayName));
        }
    }
}
