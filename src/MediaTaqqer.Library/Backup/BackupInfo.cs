using System.Text.Json.Serialization;

namespace MediaTaqqer.Library.Backup;

public enum BackupReason
{
    Daily,

    /// <summary>Vor dem ersten Start einer anderen Version.</summary>
    VersionChange,

    /// <summary>Vor dem Wiederherstellen einer anderen Sicherung.</summary>
    BeforeRestore,
    Manual
}

/// <summary>Beschreibung in der Sicherung selbst (<c>backup.json</c>).</summary>
/// <param name="Version">Version, die diese Daten zuletzt benutzt hat. Leer, wenn unbekannt.</param>
/// <param name="DataSchema">Siehe <see cref="Settings.AppInfo.DataSchema"/>.</param>
public sealed record BackupManifest(string Version, int DataSchema, [property: JsonConverter(typeof(JsonStringEnumConverter<BackupReason>))] BackupReason Reason, DateTimeOffset CreatedAt);

/// <summary>Eine vorhandene Sicherung.</summary>
public sealed record BackupInfo(string FileName, long SizeBytes, BackupManifest Manifest);

/// <summary>Sichern oder Wiederherstellen ging nicht. Die Meldung ist für den Nutzer gedacht.</summary>
public sealed class BackupException(string message, Exception? innerException = null) : Exception(message, innerException);
