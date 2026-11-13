using MediaTaqqer.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Services;

public class MkvComplianceService
{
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

