using System.Text.Json.Serialization;
using System.Text.Json;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Results;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace MediaTaqqer.Library.Compliance;

public class MkvComplianceService
{
    /// <summary>Dateiendung der Preset-Dateien.</summary>
    public const string PresetFileExtension = ".json";

    // camelCase + Enum als Text, wie im Beispiel in PLAN.md: { "name": "...", "rules": [ { "type": "DefaultAudio", ... } ] }
    private static readonly JsonSerializerOptions PresetJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _presetDirectory;
    private readonly MkvToolService _mkvTool;
    private readonly FileService _fileService;
    private readonly ILogger<MkvComplianceService> _logger;

    public MkvComplianceService(
        MkvToolService mkvTool,
        FileService fileService,
        ILogger<MkvComplianceService>? logger = null,
        string? presetDirectory = null)
    {
        _presetDirectory = presetDirectory ?? GetDefaultPresetDirectory();
        _mkvTool = mkvTool;
        _fileService = fileService;
        _logger = logger ?? NullLogger<MkvComplianceService>.Instance;
    }

    // ---------- Presets ----------

    /// <summary>Standard-Verzeichnis für Presets: %APPDATA%/MediaTaqqer/presets</summary>
    public static string GetDefaultPresetDirectory()
    {
        return Path.Combine(AppDataPaths.GetBaseDirectory(), "presets");
    }

    /// <summary>
    /// Leitet aus dem Preset-Namen einen gültigen Dateinamen ab ('Mein Standard' -> 'Mein Standard.json').
    /// Ungültige Zeichen werden durch '_' ersetzt.
    /// </summary>
    /// <exception cref="ArgumentException">Der Name ergibt keinen verwendbaren Dateinamen.</exception>
    public static string GetPresetFileName(string presetName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string((presetName ?? string.Empty).Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray())
            .Trim(' ', '.');

        if (cleaned.Length == 0)
        {
            throw new ArgumentException("Der Preset-Name ergibt keinen gültigen Dateinamen.", nameof(presetName));
        }

        return cleaned + PresetFileExtension;
    }

    /// <summary>
    /// Speichert ein Preset als JSON (atomar: erst Temp-Datei, dann Austausch). Eine vorhandene Datei wird ersetzt.
    /// </summary>
    /// <exception cref="ArgumentException">Preset ohne Namen oder leerer Dateipfad.</exception>
    public async Task SavePresetAsync(CompliancePreset preset, string filePath, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Der Dateipfad darf nicht leer sein.", nameof(filePath));
        if (string.IsNullOrWhiteSpace(preset.Name))
            throw new ArgumentException("Das Preset braucht einen Namen.", nameof(preset));

        var json = JsonSerializer.Serialize(preset, PresetJsonOptions);
        await AtomicFile.WriteAllTextAsync(filePath, json, ct);
    }

    /// <summary>
    /// Speichert das Preset im Preset-Verzeichnis (Standard: <see cref="GetDefaultPresetDirectory"/>) unter
    /// einem aus dem Namen abgeleiteten Dateinamen und liefert den vollständigen Pfad.
    /// </summary>
    public async Task<string> SavePresetToDirectoryAsync(
        CompliancePreset preset,
        string? directory = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preset);

        var path = Path.Combine(directory ?? _presetDirectory, GetPresetFileName(preset.Name));
        await SavePresetAsync(preset, path, ct);
        return path;
    }

    /// <summary>
    /// Lädt ein Preset aus einer JSON-Datei. Fehlende Felder erhalten die Standardwerte der Regeln.
    /// </summary>
    /// <exception cref="FileNotFoundException">Datei existiert nicht.</exception>
    /// <exception cref="InvalidDataException">Kein gültiges JSON / kein gültiges Preset (z. B. unbekannter Regeltyp).</exception>
    public async Task<CompliancePreset> LoadPresetAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Die Preset-Datei wurde nicht gefunden.", filePath);
        }

        var fileName = Path.GetFileName(filePath);
        var json = await File.ReadAllTextAsync(filePath, ct);

        CompliancePreset? preset;
        try
        {
            preset = JsonSerializer.Deserialize<CompliancePreset>(json, PresetJsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Die Preset-Datei '{fileName}' enthält ungültiges JSON: {ex.Message}", ex);
        }

        if (preset == null)
        {
            throw new InvalidDataException($"Die Preset-Datei '{fileName}' enthält kein Preset.");
        }

        // JSON darf Felder explizit auf null setzen: auf sichere Werte normalisieren
        preset.Rules = (preset.Rules ?? []).Where(r => r != null).ToList();
        foreach (var rule in preset.Rules)
        {
            if (!Enum.IsDefined(rule.Type))
            {
                throw new InvalidDataException($"Die Preset-Datei '{fileName}' enthält einen unbekannten Regeltyp ({rule.Type}).");
            }

            if (string.IsNullOrWhiteSpace(rule.Language)) rule.Language = "ger";
            rule.Description ??= string.Empty;
        }

        if (string.IsNullOrWhiteSpace(preset.Name))
        {
            preset.Name = Path.GetFileNameWithoutExtension(filePath);
        }

        return preset;
    }

    /// <summary>
    /// Listet alle Preset-Dateien (*.json) eines Verzeichnisses (Standard: <see cref="GetDefaultPresetDirectory"/>).
    /// Defekte Dateien werden nicht ignoriert, sondern mit Fehlertext als ungültiger Eintrag geliefert.
    /// Ein nicht vorhandenes Verzeichnis ergibt eine leere Liste.
    /// </summary>
    public async Task<List<CompliancePresetEntry>> ListPresetsAsync(string? directory = null, CancellationToken ct = default)
    {
        var folder = directory ?? _presetDirectory;
        var entries = new List<CompliancePresetEntry>();
        if (!Directory.Exists(folder)) return entries;

        foreach (var file in Directory.EnumerateFiles(folder, "*" + PresetFileExtension)
                     .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                entries.Add(new CompliancePresetEntry(file, await LoadPresetAsync(file, ct), null));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Preset-Datei {File} konnte nicht geladen werden", file);
                entries.Add(new CompliancePresetEntry(file, null, ex.Message));
            }
        }

        return entries;
    }

    /// <summary>Alle Profile: gespeicherte und die mitgelieferten, die niemand überschrieben hat.</summary>
    /// <returns>Dazu die Dateien, die sich nicht lesen ließen.</returns>
    public async Task<(List<CompliancePreset> Profiles, List<CompliancePresetEntry> Invalid)> GetProfilesAsync(string? directory = null, CancellationToken ct = default)
    {
        var entries = await ListPresetsAsync(directory, ct);
        var saved = entries.Where(e => e.Preset != null).Select(e => e.Preset!).ToList();
        var builtIn = CompliancePreset.CreateBuiltIn().Where(b => !saved.Any(s => s.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase)));
        return ([.. builtIn, .. saved], entries.Where(e => !e.IsValid).ToList());
    }

    public async Task<ComplianceScanResult> ScanFolderAsync(
        string folderPath,
        IEnumerable<ComplianceRule> rules,
        bool recursive = false,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var scanResult = new ComplianceScanResult();
        DirectoryScan scan;
        try
        {
            scan = await _fileService.ScanDirectoryAsync(folderPath, recursive, [".mkv"], ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            scanResult.WasCancelled = true;
            return scanResult;
        }

        scanResult.Problems = scan.Problems;
        var mediaFiles = scan.Files;

        int total = mediaFiles.Count;
        int current = 0;

        foreach (var file in mediaFiles)
        {
            if (ct.IsCancellationRequested)
            {
                scanResult.WasCancelled = true;
                break;
            }

            try
            {
                var mkvInfo = await _mkvTool.GetFileInfoAsync(file.FullPath, ct);
                var fileResult = CheckFile(mkvInfo, rules, ExternalSubtitleParser.FromCompanions(file));
                scanResult.Results.Add(fileResult);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                scanResult.WasCancelled = true;
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "MKV-Informationen von {File} konnten nicht gelesen werden", file.FullPath);
                scanResult.Results.Add(new FileComplianceResult
                {
                    FilePath = file.FullPath,
                    Violations =
                    [
                        new ComplianceViolation
                        {
                            FilePath = file.FullPath,
                            Description = $"Konnte MKV-Informationen nicht lesen: {ex.Message}",
                            IsAutoFixable = false
                        }
                    ]
                });
            }

            current++;
            progress?.Report((int)((double)current / total * 100));
        }

        return scanResult;
    }

    /// <param name="externalSubtitles">Untertiteldateien neben dem Video; sie zählen für die Regeln mit.</param>
    /// <param name="originalLanguage">Ohne diese Angabe entfallen Regeln, die sich auf die Originalsprache beziehen.</param>
    public FileComplianceResult CheckFile(
        MkvFileInfo info,
        IEnumerable<ComplianceRule> rules,
        IReadOnlyList<ExternalSubtitle>? externalSubtitles = null,
        string? originalLanguage = null)
    {
        var external = externalSubtitles ?? [];
        var result = new FileComplianceResult
        {
            FilePath = info.FilePath,
            MkvInfo = info
        };

        var activeRules = rules.Where(r => r.IsEnabled).Select(r => Resolve(r, originalLanguage)).OfType<ComplianceRule>().ToList();

        foreach (var rule in activeRules)
        {
            switch (rule.Type)
            {
                case ComplianceRuleType.DefaultAudio:
                    CheckDefaultAudio(info, rule, result);
                    break;
                case ComplianceRuleType.DefaultSubtitle:
                    CheckDefaultSubtitle(info, external, rule, result);
                    break;
                case ComplianceRuleType.OnlyForcedSubDefault:
                    CheckOnlyForcedSubDefault(info, rule, result);
                    break;
                case ComplianceRuleType.ForcedSubExists:
                    CheckForcedSubExists(info, external, rule, result);
                    break;
                case ComplianceRuleType.NoUndefinedLanguage:
                    CheckNoUndefinedLanguage(info, rule, result);
                    break;
                case ComplianceRuleType.UnneededLanguages when originalLanguage != null:
                    CheckUnneededLanguages(info, rule, originalLanguage, result);
                    break;
            }
        }

        return result;
    }

    /// <summary>
    /// Behebt alle automatisch behebbaren Verstöße. Fehler einzelner Dateien brechen den Lauf nicht ab,
    /// sondern werden im Ergebnis gesammelt (und protokolliert); diese Dateien behalten ihre Verstöße.
    /// Ein Abbruch wirkt zwischen zwei Dateien: Die laufende Datei wird immer fertig geschrieben, denn mkvpropedit
    /// ändert sie direkt und ein Abschuss mittendrin könnte sie beschädigen.
    /// </summary>
    public async Task<BatchResult> AutoFixAsync(
        IEnumerable<FileComplianceResult> files,
        IProgress<int>? progress = null,
        CancellationToken ct = default,
        IChangeJournal? journal = null)
    {
        var targetFiles = files.Where(f => f.Violations.Any(v => v.IsAutoFixable)).ToList();
        int total = targetFiles.Count;
        var batch = new BatchResult();

        for (int i = 0; i < total; i++)
        {
            if (ct.IsCancellationRequested)
            {
                batch.WasCancelled = true;
                break;
            }

            var file = targetFiles[i];

            var allFixEdits = file.Violations
                .Where(v => v.IsAutoFixable)
                .SelectMany(v => v.FixEdits)
                // Dedupliziere gleiche TrackId + Property (letzter gewinnt)
                .GroupBy(e => (e.TrackId, e.Property))
                .Select(g => g.Last())
                .ToList();

            if (allFixEdits.Any())
            {
                try
                {
                    await _mkvTool.ApplyBatchEditsAsync(file.FilePath, allFixEdits, CancellationToken.None, journal);
                    batch.SuccessCount++;

                    // Entferne behobene Verstöße
                    // Neue Liste statt RemoveAll: Die Oberfläche kann die alte gerade anzeigen
                    file.Violations = file.Violations.Where(v => !v.IsAutoFixable).ToList();
                }
                catch (Exception ex)
                {
                    // Mit der nächsten Datei fortfahren, den Fehler aber melden statt ihn zu verschlucken.
                    _logger.LogError(ex, "Auto-Fix für {File} fehlgeschlagen", file.FilePath);
                    batch.Errors.Add((file.FilePath, ex.Message));
                }
            }

            progress?.Report((int)((double)(i + 1) / total * 100));
        }

        return batch;
    }

    private static void CheckDefaultAudio(MkvFileInfo info, ComplianceRule rule, FileComplianceResult result)
    {
        var tracks = info.GetAudioTracks().ToList();
        if (tracks.Count == 0) return;

        var defaults = tracks.Where(t => t.IsDefault).ToList();
        if (defaults.Count == 1 && LanguageCodes.AreSame(defaults[0].Language, rule.Language)) return;

        // Schon als Standard gesetzte Spur behalten, Kommentarspuren nur im Notfall nehmen
        var target = tracks
            .Where(t => LanguageCodes.AreSame(t.Language, rule.Language))
            .OrderBy(t => t.IsCommentary)
            .ThenByDescending(t => t.IsDefault)
            .FirstOrDefault();

        var description = defaults.Count switch
        {
            0 => $"Kein Ton ist als Standard gesetzt, erwartet: {Name(rule.Language)}",
            1 => $"Standard-Ton ist {ListLanguages(defaults)} statt {Name(rule.Language)}",
            _ => $"{defaults.Count} Audiospuren sind zugleich Standard ({ListLanguages(defaults)}), erwartet: nur {Name(rule.Language)}"
        };

        AddViolation(info, rule, result,
            target != null ? description : $"{description} (keine Tonspur in dieser Sprache vorhanden)",
            target != null ? MakeOnlyDefault(target, tracks) : []);
    }

    private static void CheckDefaultSubtitle(
        MkvFileInfo info, IReadOnlyList<ExternalSubtitle> external, ComplianceRule rule, FileComplianceResult result)
    {
        var tracks = info.GetSubtitleTracks().ToList();
        if (tracks.Count == 0) return;

        var expected = rule.MustBeForced ? $"{Name(rule.Language)} (erzwungen)" : Name(rule.Language);
        var defaults = tracks.Where(t => t.IsDefault).ToList();

        // Ohne „nur Forced“ ist der vollständige Untertitel gemeint, nicht der für Hörgeschädigte oder ein Kommentar
        var target = tracks
            .Where(t => LanguageCodes.AreSame(t.Language, rule.Language) && (!rule.MustBeForced || IsForcedSubtitle(t)))
            .OrderBy(t => t.IsCommentary)
            .ThenByDescending(t => t.IsDefault)
            .ThenBy(t => !rule.MustBeForced && IsForcedSubtitle(t))
            .ThenBy(t => t.IsHearingImpaired)
            .FirstOrDefault();

        if (target != null)
        {
            if (defaults.Count == 1 && defaults[0] == target) return;

            var edits = MakeOnlyDefault(target, tracks);
            if (rule.MustBeForced)
            {
                edits.Add(SetFlag(target, "flag-forced", true));
            }

            AddViolation(info, rule, result, DescribeDefaultSubtitles(defaults, expected), edits);
            return;
        }

        var hasExternal = external.Any(e =>
            LanguageCodes.AreSame(e.Language, rule.Language) && (!rule.MustBeForced || e.IsForced));
        if (hasExternal)
        {
            // Der passende Untertitel liegt neben dem Video: eingebettete Standardspuren würden ihn verdrängen
            if (defaults.Count == 0) return;

            AddViolation(info, rule, result,
                $"Eingebetteter Standard-Untertitel ({ListLanguages(defaults)}) verdrängt die Untertiteldatei {expected}",
                defaults.Select(t => SetFlag(t, "flag-default", false)).ToList());
            return;
        }

        if (rule.IgnoreMissing) return;

        AddViolation(info, rule, result,
            $"{DescribeDefaultSubtitles(defaults, expected)} (in und neben der Datei nicht vorhanden)", []);
    }

    private static string DescribeDefaultSubtitles(List<MkvTrack> defaults, string expected) => defaults.Count switch
    {
        0 => $"Kein Untertitel ist als Standard gesetzt, erwartet: {expected}",
        1 => $"Standard-Untertitel ist {ListLanguages(defaults)} statt {expected}",
        _ => $"{defaults.Count} Untertitel sind zugleich Standard ({ListLanguages(defaults)}), erwartet: nur {expected}"
    };

    private static void CheckOnlyForcedSubDefault(MkvFileInfo info, ComplianceRule rule, FileComplianceResult result)
    {
        foreach (var track in info.GetSubtitleTracks().Where(t => t.IsDefault && !IsForcedSubtitle(t)))
        {
            AddViolation(info, rule, result,
                $"Vollständiger Untertitel {Name(track.Language)} ({track.Name ?? $"Spur {track.Id}"}) ist als Standard gesetzt",
                [SetFlag(track, "flag-default", false)]);
        }
    }

    private static void CheckForcedSubExists(
        MkvFileInfo info, IReadOnlyList<ExternalSubtitle> external, ComplianceRule rule, FileComplianceResult result)
    {
        var exists =
            info.GetSubtitleTracks().Any(t => LanguageCodes.AreSame(t.Language, rule.Language) && IsForcedSubtitle(t)) ||
            external.Any(e => e.IsForced && LanguageCodes.AreSame(e.Language, rule.Language));

        if (!exists)
        {
            AddViolation(info, rule, result, $"Kein erzwungener Untertitel in {Name(rule.Language)} vorhanden", []);
        }
    }

    /// <summary>Setzt die Originalsprache ein, <c>null</c>, wenn sie nicht bekannt ist.</summary>
    private static ComplianceRule? Resolve(ComplianceRule rule, string? originalLanguage)
    {
        if (rule.Language != ComplianceRule.OriginalLanguage) return rule;
        if (originalLanguage == null) return null;

        var resolved = rule.Clone();
        resolved.Language = originalLanguage;
        return resolved;
    }

    /// <summary>Nur melden: Entfernen lässt sich eine Spur nur, indem die Datei neu geschrieben wird.</summary>
    private static void CheckUnneededLanguages(MkvFileInfo info, ComplianceRule rule, string originalLanguage, FileComplianceResult result)
    {
        var unneeded = info.Tracks.Where(t => TrackSelection.IsUnneeded(t, [rule.Language, originalLanguage])).ToList();
        if (unneeded.Count == 0) return;

        var languages = string.Join(", ", unneeded.Select(t => LanguageCodes.GetName(t.Language)).Distinct());
        AddViolation(info, rule, result, $"{(unneeded.Count == 1 ? "1 Spur" : $"{unneeded.Count} Spuren")} in weiteren Sprachen: {languages}", []);
    }

    private static void CheckNoUndefinedLanguage(MkvFileInfo info, ComplianceRule rule, FileComplianceResult result)
    {
        foreach (var track in info.Tracks.Where(t =>
                     t.Type != TrackType.Video && LanguageCodes.AreSame(t.Language, LanguageCodes.Undefined)))
        {
            AddViolation(info, rule, result,
                $"Spur {track.Id} ({(track.Type == TrackType.Audio ? "Ton" : "Untertitel")}) nennt keine Sprache", []);
        }
    }

    /// <summary>Viele Dateien kennzeichnen erzwungene Untertitel nur im Namen der Spur.</summary>
    private static bool IsForcedSubtitle(MkvTrack track) =>
        track.IsForced || (track.Name?.Contains("forced", StringComparison.OrdinalIgnoreCase) ?? false);

    private static string ListLanguages(IEnumerable<MkvTrack> tracks) =>
        string.Join(", ", tracks.Select(t => $"{Name(t.Language)}{(t.Type == TrackType.Subtitles && IsForcedSubtitle(t) ? " (erzwungen)" : "")}"));

    private static string Name(string language) => LanguageCodes.GetName(language);

    private static List<TrackEdit> MakeOnlyDefault(MkvTrack target, IEnumerable<MkvTrack> tracks) =>
        tracks.Select(t => SetFlag(t, "flag-default", t == target)).ToList();

    private static TrackEdit SetFlag(MkvTrack track, string property, bool value) => new()
    {
        TrackId = track.Id,
        TrackUid = track.Uid,
        Property = property,
        Value = value ? "1" : "0"
    };

    /// <summary>Ein Verstoß gilt als automatisch behebbar, wenn es Änderungen dafür gibt.</summary>
    private static void AddViolation(
        MkvFileInfo info, ComplianceRule rule, FileComplianceResult result, string description, List<TrackEdit> edits)
    {
        result.Violations.Add(new ComplianceViolation
        {
            FilePath = info.FilePath,
            Rule = rule,
            Description = description,
            IsAutoFixable = edits.Count > 0,
            FixEdits = edits
        });
    }
}
