using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Library.Compliance;

public enum ComplianceRuleType
{
    DefaultAudio,            // Ein Audio-Track mit Sprache X muss Default sein
    DefaultSubtitle,         // Ein Sub-Track mit Sprache X (und optional Forced) muss Default sein
    ForcedSubExists,         // Ein Forced-Sub in Sprache X muss existieren
    NoUndefinedLanguage,     // Keine Tracks mit Sprache "und" (undefined)
    OnlyForcedSubDefault     // Volluntertitel dürfen nicht Default sein, nur Forced
}

public class ComplianceRule
{
    public ComplianceRuleType Type { get; set; }
    public string Language { get; set; } = "ger";
    public bool MustBeForced { get; set; } = true;
    public string Description { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;

    /// <summary>Unabhängige Kopie, damit das Bearbeiten (z. B. Schalter in der UI) das gespeicherte Preset nicht verändert.</summary>
    public ComplianceRule Clone() => (ComplianceRule)MemberwiseClone();
}

public class ComplianceViolation
{
    public string FilePath { get; set; } = string.Empty;
    public ComplianceRule Rule { get; set; } = new();
    public string Description { get; set; } = string.Empty;
    public bool IsAutoFixable { get; set; }
    public List<TrackEdit> FixEdits { get; set; } = [];
}

public class FileComplianceResult
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public bool Passed => !Violations.Any();
    public List<ComplianceViolation> Violations { get; set; } = [];
    public MkvFileInfo? MkvInfo { get; set; }
}

public class ComplianceScanResult
{
    public int TotalFiles => Results.Count;
    public int PassedFiles => Results.Count(r => r.Passed);
    public int FailedFiles => Results.Count(r => !r.Passed);
    public int AutoFixableViolationsCount => Results.SelectMany(r => r.Violations).Count(v => v.IsAutoFixable);
    public List<FileComplianceResult> Results { get; set; } = [];

    /// <summary>Ordner und Dateien, die nicht gelesen und deshalb auch nicht geprüft werden konnten.</summary>
    public List<ScanProblem> Problems { get; set; } = [];

    /// <summary>Der Scan wurde abgebrochen, <see cref="Results"/> enthält nur die bis dahin geprüften Dateien.</summary>
    public bool WasCancelled { get; set; }
}

/// <summary>Eine Datei aus dem Preset-Verzeichnis: entweder erfolgreich geladen oder mit Fehlertext.</summary>
public record CompliancePresetEntry(string FilePath, CompliancePreset? Preset, string? Error)
{
    public bool IsValid => Preset != null;
}

public class CompliancePreset
{
    public string Name { get; set; } = string.Empty;
    public List<ComplianceRule> Rules { get; set; } = [];

    public static CompliancePreset CreateDefault()
    {
        return new CompliancePreset
        {
            Name = "Jellyfin Standard (Deutsch)",
            Rules =
            [
                new ComplianceRule
                {
                    Type = ComplianceRuleType.DefaultAudio,
                    Language = "ger",
                    Description = "Standard-Audio muss Deutsch ('ger' oder 'deu') sein",
                    IsEnabled = true
                },
                new ComplianceRule
                {
                    Type = ComplianceRuleType.DefaultSubtitle,
                    Language = "ger",
                    MustBeForced = true,
                    Description = "Standard-Untertitel muss 'German Forced' sein",
                    IsEnabled = true
                },
                new ComplianceRule
                {
                    Type = ComplianceRuleType.OnlyForcedSubDefault,
                    Description = "Keine Volluntertitel als Standard (nur Forced)",
                    IsEnabled = true
                },
                new ComplianceRule
                {
                    Type = ComplianceRuleType.ForcedSubExists,
                    Language = "ger",
                    Description = "Deutscher Forced-Untertitel muss vorhanden sein",
                    IsEnabled = true
                }
            ]
        };
    }
}

