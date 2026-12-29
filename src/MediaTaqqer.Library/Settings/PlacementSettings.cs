using MediaTaqqer.Core.Placement;

namespace MediaTaqqer.Library.Settings;

/// <summary>
/// Was für alle Zielordner gilt. Die Strategie steht an der Kategorie, die Reserve gehört zur Platte und gilt deshalb
/// überall, wo eine Kategorie mehrere Zielordner hat.
/// </summary>
public sealed class PlacementSettings
{
    public const int DefaultReserveGigabytes = 20;
    public const int MaxReservePercent = 50;

    /// <summary>Höher ist ein Tippfehler, und die Umrechnung in Bytes liefe irgendwann über.</summary>
    public const int MaxReserveGigabytes = 1_000_000;

    /// <summary>So viel sollen neue Titel frei lassen. Es gilt der größere Wert aus diesem und <see cref="ReservePercent"/>.</summary>
    public int ReserveGigabytes { get; set; } = DefaultReserveGigabytes;

    public int ReservePercent { get; set; }

    public StorageReserve ToReserve() => new(ReserveGigabytes * 1024L * 1024 * 1024, ReservePercent);

    /// <summary>Was ein Speichern verhindert, oder <c>null</c>.</summary>
    public string? GetProblem()
    {
        if (ReserveGigabytes is < 0 or > MaxReserveGigabytes) return $"Die Reserve muss zwischen 0 und {MaxReserveGigabytes} GB liegen.";
        return ReservePercent is < 0 or > MaxReservePercent ? $"Die Reserve in Prozent muss zwischen 0 und {MaxReservePercent} liegen." : null;
    }

    public PlacementSettings Clone() => (PlacementSettings)MemberwiseClone();
}
