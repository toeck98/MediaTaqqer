namespace MediaTaqqer.Core.FileSystem;

/// <summary>Ein Einhängepunkt oder Laufwerk.</summary>
/// <param name="Path">Normalisierter Pfad.</param>
/// <param name="Id">Gleich, wenn zwei Einhängepunkte sich denselben Speicher teilen.</param>
public readonly record struct MountPoint(string Path, string Id);

/// <summary>Größe eines Speichers in Bytes, <c>null</c>, wenn sie sich nicht ermitteln lässt.</summary>
public readonly record struct DiskSize(long? FreeBytes, long? TotalBytes);

/// <summary>Der Speicher hinter einem Pfad, wie er gerade aussieht.</summary>
/// <param name="Mount">Einhängepunkt. Nur innerhalb davon ist Verschieben ein Umbenennen.</param>
/// <param name="Id">Gleich, wenn zwei Einhängepunkte sich denselben Speicher teilen. Ihr freier Platz zählt dann nur einmal.</param>
public sealed record Volume(string Mount, string Id, long? FreeBytes, long? TotalBytes);
