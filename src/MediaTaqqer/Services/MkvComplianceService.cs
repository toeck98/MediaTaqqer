using System.Text.Json;
using System.Text.Json.Serialization;
using MediaTaqqer.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Services;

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

    private readonly MkvToolService _mkvTool;
    private readonly FileService _fileService;
    private readonly ILogger<MkvComplianceService> _logger;

    public MkvComplianceService(
        MkvToolService mkvTool,
        FileService fileService,
        ILogger<MkvComplianceService>? logger = null)
    {
        _mkvTool = mkvTool;
        _fileService = fileService;
        _logger = logger ?? NullLogger<MkvComplianceService>.Instance;
    }

    // ---------- Presets ----------

    /// <summary>Standard-Verzeichnis für Presets: %APPDATA%/MediaTaqqer/presets</summary>
    public static string GetDefaultPresetDirectory()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "MediaTaqqer", "presets");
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

        var path = Path.Combine(directory ?? GetDefaultPresetDirectory(), GetPresetFileName(preset.Name));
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
        var folder = directory ?? GetDefaultPresetDirectory();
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

    public async Task<ComplianceScanResult> ScanFolderAsync(
        string folderPath,
        IEnumerable<ComplianceRule> rules,
        bool recursive = false,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var scanResult = new ComplianceScanResult();
        var mediaFiles = await _fileService.ScanDirectoryAsync(folderPath, recursive, [".mkv"], ct);

        int total = mediaFiles.Count;
        int current = 0;

        foreach (var file in mediaFiles)
        {
            if (ct.IsCancellationRequested) break;

            try
            {
                var mkvInfo = await _mkvTool.GetFileInfoAsync(file.FullPath, ct);
                var fileResult = CheckFile(mkvInfo, rules);
                scanResult.Results.Add(fileResult);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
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

    public FileComplianceResult CheckFile(MkvFileInfo info, IEnumerable<ComplianceRule> rules)
    {
        var result = new FileComplianceResult
        {
            FilePath = info.FilePath,
            MkvInfo = info
        };

        var activeRules = rules.Where(r => r.IsEnabled).ToList();

        foreach (var rule in activeRules)
        {
            switch (rule.Type)
            {
                case ComplianceRuleType.DefaultAudio:
                    CheckDefaultAudio(info, rule, result);
                    break;
                case ComplianceRuleType.DefaultSubtitle:
                    CheckDefaultSubtitle(info, rule, result);
                    break;
                case ComplianceRuleType.OnlyForcedSubDefault:
                    CheckOnlyForcedSubDefault(info, rule, result);
                    break;
                case ComplianceRuleType.ForcedSubExists:
                    CheckForcedSubExists(info, rule, result);
                    break;
                case ComplianceRuleType.NoUndefinedLanguage:
                    CheckNoUndefinedLanguage(info, rule, result);
                    break;
            }
        }

        return result;
    }

    /// <summary>
    /// Behebt alle automatisch behebbaren Verstöße. Fehler einzelner Dateien brechen den Lauf nicht ab,
    /// sondern werden im Ergebnis gesammelt (und protokolliert); diese Dateien behalten ihre Verstöße.
    /// </summary>
    public async Task<BatchResult> AutoFixAsync(
        IEnumerable<FileComplianceResult> files,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var targetFiles = files.Where(f => f.Violations.Any(v => v.IsAutoFixable)).ToList();
        int total = targetFiles.Count;
        var batch = new BatchResult();

        for (int i = 0; i < total; i++)
        {
            if (ct.IsCancellationRequested) break;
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
                    await _mkvTool.ApplyBatchEditsAsync(file.FilePath, allFixEdits, ct);
                    batch.SuccessCount++;

                    // Entferne behobene Verstöße
                    file.Violations.RemoveAll(v => v.IsAutoFixable);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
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
        var audioTracks = info.GetAudioTracks().ToList();
        if (!audioTracks.Any()) return;

        var defaultAudio = audioTracks.FirstOrDefault(a => a.IsDefault);
        bool isCompliant = defaultAudio != null && IsLanguageMatch(defaultAudio.Language, rule.Language);

        if (!isCompliant)
        {
            var matchingAudio = audioTracks.FirstOrDefault(a => IsLanguageMatch(a.Language, rule.Language));
            var violation = new ComplianceViolation
            {
                FilePath = info.FilePath,
                Rule = rule,
                Description = defaultAudio != null
                    ? $"Standard-Audio ist '{defaultAudio.Language}' statt '{rule.Language}'"
                    : $"Kein Standard-Audio-Track gesetzt (erwartet: '{rule.Language}')"
            };

            if (matchingAudio != null)
            {
                violation.IsAutoFixable = true;
                // Den passenden Track auf default=1 setzen
                violation.FixEdits.Add(new TrackEdit
                {
                    TrackId = matchingAudio.Id,
                    TrackUid = matchingAudio.Uid,
                    Property = "flag-default",
                    Value = "1"
                });

                // Alle anderen Audiospuren auf default=0 setzen
                foreach (var other in audioTracks.Where(a => a.Id != matchingAudio.Id))
                {
                    violation.FixEdits.Add(new TrackEdit
                    {
                        TrackId = other.Id,
                        TrackUid = other.Uid,
                        Property = "flag-default",
                        Value = "0"
                    });
                }
            }
            else
            {
                violation.IsAutoFixable = false;
                violation.Description += $" (Kein Audio-Track in Sprache '{rule.Language}' vorhanden)";
            }

            result.Violations.Add(violation);
        }
    }

    private static void CheckDefaultSubtitle(MkvFileInfo info, ComplianceRule rule, FileComplianceResult result)
    {
        var subTracks = info.GetSubtitleTracks().ToList();
        if (!subTracks.Any()) return;

        var defaultSub = subTracks.FirstOrDefault(s => s.IsDefault);

        if (rule.MustBeForced)
        {
            // Erwartung: German Forced muss Default sein
            var matchingForcedSub = subTracks.FirstOrDefault(s =>
                IsLanguageMatch(s.Language, rule.Language) && (s.IsForced || (s.Name?.Contains("forced", StringComparison.OrdinalIgnoreCase) ?? false)));

            bool isCompliant = defaultSub != null && defaultSub == matchingForcedSub;

            if (!isCompliant)
            {
                var violation = new ComplianceViolation
                {
                    FilePath = info.FilePath,
                    Rule = rule,
                    Description = defaultSub != null
                        ? $"Standard-Untertitel ist nicht '{rule.Language} Forced' (aktuell: '{defaultSub.Language}'{(defaultSub.IsForced ? " Forced" : "")})"
                        : $"Kein Standard-Untertitel gesetzt (erwartet: '{rule.Language} Forced')"
                };

                if (matchingForcedSub != null)
                {
                    violation.IsAutoFixable = true;
                    // Sicherstellen, dass forced=1 und default=1
                    violation.FixEdits.Add(new TrackEdit
                    {
                        TrackId = matchingForcedSub.Id,
                        TrackUid = matchingForcedSub.Uid,
                        Property = "flag-default",
                        Value = "1"
                    });
                    violation.FixEdits.Add(new TrackEdit
                    {
                        TrackId = matchingForcedSub.Id,
                        TrackUid = matchingForcedSub.Uid,
                        Property = "flag-forced",
                        Value = "1"
                    });

                    // Alle anderen Untertitel auf default=0
                    foreach (var other in subTracks.Where(s => s.Id != matchingForcedSub.Id))
                    {
                        violation.FixEdits.Add(new TrackEdit
                        {
                            TrackId = other.Id,
                            TrackUid = other.Uid,
                            Property = "flag-default",
                            Value = "0"
                        });
                    }
                }
                else
                {
                    violation.IsAutoFixable = false;
                    violation.Description += $" (Kein '{rule.Language} Forced'-Untertitel in der Datei gefunden)";
                }

                result.Violations.Add(violation);
            }
        }
    }

    private static void CheckOnlyForcedSubDefault(MkvFileInfo info, ComplianceRule rule, FileComplianceResult result)
    {
        var defaultSub = info.GetDefaultSubtitle();
        if (defaultSub != null && !defaultSub.IsForced && !(defaultSub.Name?.Contains("forced", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            result.Violations.Add(new ComplianceViolation
            {
                FilePath = info.FilePath,
                Rule = rule,
                Description = $"Volluntertitel '{defaultSub.Language}' ({defaultSub.Name ?? "Track " + defaultSub.Id}) ist als Standard aktiv",
                IsAutoFixable = true,
                FixEdits =
                [
                    new TrackEdit
                    {
                        TrackId = defaultSub.Id,
                        TrackUid = defaultSub.Uid,
                        Property = "flag-default",
                        Value = "0"
                    }
                ]
            });
        }
    }

    private static void CheckForcedSubExists(MkvFileInfo info, ComplianceRule rule, FileComplianceResult result)
    {
        var subTracks = info.GetSubtitleTracks().ToList();
        var exists = subTracks.Any(s =>
            IsLanguageMatch(s.Language, rule.Language) &&
            (s.IsForced || (s.Name?.Contains("forced", StringComparison.OrdinalIgnoreCase) ?? false)));

        if (!exists)
        {
            result.Violations.Add(new ComplianceViolation
            {
                FilePath = info.FilePath,
                Rule = rule,
                Description = $"Kein Forced-Untertitel in Sprache '{rule.Language}' vorhanden",
                IsAutoFixable = false
            });
        }
    }

    private static void CheckNoUndefinedLanguage(MkvFileInfo info, ComplianceRule rule, FileComplianceResult result)
    {
        var undefinedTracks = info.Tracks.Where(t => t.Type != TrackType.Video && (string.IsNullOrWhiteSpace(t.Language) || t.Language == "und")).ToList();
        foreach (var t in undefinedTracks)
        {
            result.Violations.Add(new ComplianceViolation
            {
                FilePath = info.FilePath,
                Rule = rule,
                Description = $"Track {t.Id} ({t.Type}) hat keine Sprache angegeben ('{t.Language}')",
                IsAutoFixable = false
            });
        }
    }

    public static bool IsLanguageMatch(string langA, string langB)
    {
        var cleanA = langA.Trim().ToLowerInvariant();
        var cleanB = langB.Trim().ToLowerInvariant();

        if (cleanA == cleanB) return true;

        // Deutsch-Varianten (de, deu, ger)
        if ((cleanA is "de" or "deu" or "ger") && (cleanB is "de" or "deu" or "ger"))
            return true;

        // Englisch-Varianten (en, eng)
        if ((cleanA is "en" or "eng") && (cleanB is "en" or "eng"))
            return true;

        return false;
    }
}

