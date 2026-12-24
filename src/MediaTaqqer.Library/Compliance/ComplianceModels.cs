using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Library.Compliance;

public enum ComplianceRuleType
{
    DefaultAudio,            // Ein Audio-Track mit Sprache X muss Default sein
    DefaultSubtitle,         // Ein Sub-Track mit Sprache X (und optional Forced) muss Default sein
    ForcedSubExists,         // Ein Forced-Sub in Sprache X muss existieren
    NoUndefinedLanguage,     // Keine Tracks mit Sprache "und" (undefined)
    OnlyForcedSubDefault,    // Volluntertitel dürfen nicht Default sein, nur Forced
    UnneededLanguages        // Spuren, die weder Sprache X noch die Originalsprache haben, werden gemeldet
}

public class ComplianceRule
{
    /// <summary>Steht als <see cref="Language"/> für die Originalsprache des Titels.</summary>
    public const string OriginalLanguage = "original";

    public ComplianceRuleType Type { get; set; }
    public string Language { get; set; } = "ger";
    public bool MustBeForced { get; set; } = true;

    /// <summary>Kein Verstoß, wenn es die gewünschte Untertitelspur gar nicht gibt. Gibt es sie, muss sie Standard sein.</summary>
    public bool IgnoreMissing { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;

    /// <summary>Was die Regel verlangt, für die Oberfläche.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Summary
    {
        get
        {
            var language = Language == OriginalLanguage ? "Originalsprache" : LanguageCodes.GetName(Language);
            return Type switch
            {
                ComplianceRuleType.DefaultAudio => $"Standard-Ton: {language}",
                ComplianceRuleType.DefaultSubtitle => $"Standard-Untertitel: {language}{(MustBeForced ? ", nur erzwungene" : ", vollständige")}{(IgnoreMissing ? " (falls vorhanden)" : "")}",
                ComplianceRuleType.ForcedSubExists => $"Erzwungene Untertitel vorhanden: {language}",
                ComplianceRuleType.OnlyForcedSubDefault => "Vollständige Untertitel nie als Standard",
                ComplianceRuleType.NoUndefinedLanguage => "Jede Spur nennt ihre Sprache",
                ComplianceRuleType.UnneededLanguages => $"Andere Sprachen als {language} und die Originalsprache melden",
                _ => Description
            };
        }
    }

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

    public const string German = "Deutsch";
    public const string Anime = "Anime: Originalton mit deutschen Untertiteln";

    /// <summary>Mitgelieferte Profile. Eine gespeicherte Datei mit demselben Namen geht vor.</summary>
    public static IReadOnlyList<CompliancePreset> CreateBuiltIn() =>
    [
        new()
        {
            Name = German,
            Rules =
            [
                new ComplianceRule { Type = ComplianceRuleType.DefaultAudio },
                new ComplianceRule { Type = ComplianceRuleType.DefaultSubtitle, IgnoreMissing = true },
                new ComplianceRule { Type = ComplianceRuleType.OnlyForcedSubDefault },
                new ComplianceRule { Type = ComplianceRuleType.NoUndefinedLanguage },
                new ComplianceRule { Type = ComplianceRuleType.UnneededLanguages }
            ]
        },
        new()
        {
            Name = Anime,
            Rules =
            [
                new ComplianceRule { Type = ComplianceRuleType.DefaultAudio, Language = ComplianceRule.OriginalLanguage },
                new ComplianceRule { Type = ComplianceRuleType.DefaultSubtitle, MustBeForced = false },
                new ComplianceRule { Type = ComplianceRuleType.NoUndefinedLanguage },
                new ComplianceRule { Type = ComplianceRuleType.UnneededLanguages }
            ]
        },
        CreateDefault()
    ];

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

