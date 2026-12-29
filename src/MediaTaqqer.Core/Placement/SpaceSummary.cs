using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Placement;

/// <summary>Ein Zielordner und sein geplanter Verbrauch in der aktuellen Auswahl.</summary>
public sealed record VolumeUsage(string LibraryPath, Volume Volume, long Bytes, string Label);

/// <summary>Zusammenfassung je physischem Laufwerk für die Speicherleiste im Eingang.</summary>
public sealed record VolumeBar(string Key, string Label, long? FreeBytes, long? TotalBytes, long PlannedBytes)
{
    public long? AfterBytes => FreeBytes == null ? null : FreeBytes.Value - PlannedBytes;
    public long ShortfallBytes => AfterBytes is < 0 ? -AfterBytes.Value : 0;
    public bool IsOverbooked => ShortfallBytes > 0;

    /// <summary>Auslastung in Prozent nach der geplanten Übertragung, oder <c>null</c> bei unbekannter Größe.</summary>
    public double? UsedPercentAfter
    {
        get
        {
            if (TotalBytes is not > 0 || FreeBytes == null) return null;
            var used = TotalBytes.Value - FreeBytes.Value + PlannedBytes;
            return Math.Clamp(used * 100.0 / TotalBytes.Value, 0, 100);
        }
    }
}

/// <summary>Fasst den geplanten Speicherverbrauch nach physischem Laufwerk zusammen.</summary>
public static class SpaceSummary
{
    public static IReadOnlyList<VolumeBar> Summarize(IEnumerable<VolumeUsage> usages)
    {
        var grouped = new List<(string Key, List<VolumeUsage> Items)>();
        var byKey = new Dictionary<string, List<VolumeUsage>>(StringComparer.Ordinal);

        foreach (var usage in usages)
        {
            var key = usage.Volume.Id ?? usage.LibraryPath;
            if (!byKey.TryGetValue(key, out var list))
            {
                byKey[key] = list = [];
                grouped.Add((key, list));
            }

            list.Add(usage);
        }

        return grouped.Select(group =>
        {
            var first = group.Items[0];
            var labels = group.Items.Select(i => i.Label).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var label = labels.Count == 1 ? labels[0] : string.Join(", ", labels);
            return new VolumeBar(group.Key, label, first.Volume.FreeBytes, first.Volume.TotalBytes, group.Items.Sum(i => i.Bytes));
        }).ToList();
    }
}
