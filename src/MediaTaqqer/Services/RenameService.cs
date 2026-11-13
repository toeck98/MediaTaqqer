using System.Text.RegularExpressions;
using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public partial class RenameService
{
    // Wortgrenzen per Lookaround statt \b: '_' zählt bei \b als Wortzeichen, sodass Tags in
    // 'Show_1080p_x264' nicht erkannt würden. Hier begrenzen nur Buchstaben/Ziffern ein Tag,
    // dadurch bleiben Titel wie 'Warehouse 13' oder '1923' unangetastet ('x264' trifft nicht 'Box2640').
    private static readonly Regex SceneTagsRegex = new(
        @"(?<![A-Za-z0-9])(1080p|720p|480p|2160p|4k|uhd|bluray|blu-ray|bdrip|web-dl|webdl|webrip|web|hdtv|x264|x265|h\.264|h\.265|hevc|avc|h264|h265|10bit|remux|aac|dts|ac3|eac3|ddp?[257]\.[01]|truehd|atmos|dl|german|dubbed|synced|proper|repack|rerip)(?![A-Za-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ReleaseGroupRegex = new(
        @"-[a-zA-Z0-9_]+$",
        RegexOptions.Compiled);

    private static readonly Regex MultipleWhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    // Unterstützte Muster (Doppelfolgen jeweils mit zweiter Episode):
    //   S01E02, S01E02E03, S01E02-E03, S01E02-03  und  1x02, 1x02-03
    // Lookarounds verhindern Fehltreffer: '1920x1080' (Auflösung) ist keine Episode 'x',
    // 'S01E01-720p' / 'S01E01-1080p' machen 720/1080 nicht zur zweiten Episode.
    private static readonly Regex SeasonEpisodeRegex = new(
        @"(?<![A-Za-z0-9])[sS](?<s>\d{1,2})[eE](?<e>\d{1,3})(?:(?:-[eE]?|[eE])(?<e2>\d{1,3})(?![\dpPiI]))?" +
        @"|(?<!\d)(?<s2>\d{1,2})x(?<e3>\d{1,3})(?:-(?<e4>\d{1,3})(?![\dpPiI]))?(?!\d)",
        RegexOptions.Compiled);

    public List<RenameJob> GeneratePreview(
        List<MediaFile> files,
        List<Episode> episodes,
        SeriesProfile profile)
    {
        var jobs = new List<RenameJob>();
        var targetPathsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Namensmuster für Serien/Dokus; leer = Jellyfin-Standard. Filme verwenden immer 'Titel (Jahr)'.
        var pattern = string.IsNullOrWhiteSpace(profile.NamingPattern)
            ? SeriesProfile.DefaultNamingPattern
            : profile.NamingPattern;
        string? patternError = null;
        if (profile.Type != MediaType.Film)
        {
            NamingPatternFormatter.TryValidate(pattern, out patternError);
        }

        for (int i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var episode = i < episodes.Count ? episodes[i] : null;

            var job = new RenameJob
            {
                SourceFile = file,
                TargetEpisode = episode
            };

            // Zielverzeichnis berechnen (ggf. Season XX)
            var targetDir = file.DirectoryPath;
            if (profile.Type == MediaType.Series && profile.CreateSeasonFolders)
            {
                var seasonDirName = $"Season {profile.SeasonNumber:D2}";
                // Wenn wir nicht schon im Season-Ordner sind, hängen wir ihn an
                var currentDirName = Path.GetFileName(targetDir.TrimEnd('\\', '/').Replace('\\', '/'));
                if (!currentDirName.Equals(seasonDirName, StringComparison.OrdinalIgnoreCase))
                {
                    targetDir = Path.Combine(targetDir, seasonDirName);
                }
            }
            job.TargetDirectory = targetDir;

            if (episode != null)
            {
                string newName;
                if (profile.Type == MediaType.Film)
                {
                    var yearPart = profile.Year.HasValue ? $" ({profile.Year.Value})" : string.Empty;
                    newName = $"{profile.SeriesName}{yearPart}{file.Extension}";
                }
                else
                {
                    // Ein ungültiges Muster darf nie zu "irgendwelchen" Dateinamen führen: Job nicht ausführbar (Warning)
                    if (patternError != null)
                    {
                        job.Status = RenameStatus.Warning;
                        job.NewFileName = file.FileName;
                        job.Message = $"Ungültiges Namensmuster: {patternError}";
                        jobs.Add(job);
                        continue;
                    }

                    // Serien & Dokus: konfigurierbares Muster, Standard = Jellyfin-Konvention
                    // 'SeriesName S01E01 Title.ext' (siehe NamingPatternFormatter)
                    var baseName = NamingPatternFormatter.Format(pattern, new NamingValues(
                        SeriesName: profile.SeriesName,
                        Season: profile.SeasonNumber,
                        Episode: episode.EpisodeNumber,
                        SecondEpisode: episode.IsDoubleEpisode ? episode.SecondEpisodeNumber : null,
                        Title: episode.Title,
                        Year: profile.Year,
                        EpisodePadding: profile.EpisodeNumberPadding));

                    if (string.IsNullOrWhiteSpace(baseName))
                    {
                        job.Status = RenameStatus.Warning;
                        job.NewFileName = file.FileName;
                        job.Message = "Das Namensmuster ergibt für diese Datei einen leeren Dateinamen.";
                        jobs.Add(job);
                        continue;
                    }

                    newName = baseName + file.Extension;
                }

                if (profile.ReplaceUmlauts)
                {
                    newName = ReplaceGermanUmlauts(newName);
                }

                newName = EpisodeScraperService.SanitizeTitle(newName);
                job.NewFileName = newName;

                // Sidecar-Renames berechnen
                var newBaseName = Path.GetFileNameWithoutExtension(newName);
                var oldBaseName = Path.GetFileNameWithoutExtension(file.FileName);

                foreach (var companion in file.CompanionFiles)
                {
                    var compFileName = Path.GetFileName(companion.Replace('\\', '/'));
                    // Nur bei exakter Zugehörigkeit (Trennzeichen/Ende nach dem Basisnamen) den Suffix übernehmen,
                    // sonst nur die Endung - verhindert z. B. 'NeuerName0.srt' aus 'Episode 10.srt'.
                    var compSuffix = SidecarMatcher.GetSuffix(oldBaseName, compFileName);

                    var newCompName = $"{newBaseName}{compSuffix}";
                    job.CompanionRenames.Add(new CompanionRenameItem
                    {
                        OriginalPath = companion,
                        NewPath = Path.Combine(targetDir, newCompName)
                    });
                }

                // Status prüfen
                var fullNewPath = Path.Combine(targetDir, newName);

                // Dieselbe Datei, wenn Verzeichnis und Name ohne Beachtung der Groß-/Kleinschreibung gleich sind.
                // Ein reiner Case-Change ('show.mkv' -> 'Show.mkv') ist daher weder ein Konflikt
                // (die "Zieldatei" ist die Quelldatei selbst) noch "unverändert".
                var sameDirectory = targetDir.Equals(file.DirectoryPath, StringComparison.OrdinalIgnoreCase);
                var sameNameIgnoringCase = newName.Equals(file.FileName, StringComparison.OrdinalIgnoreCase);
                var sameNameExactly = newName.Equals(file.FileName, StringComparison.Ordinal);
                var targetIsSourceFile = sameDirectory && sameNameIgnoringCase;

                if (targetPathsSeen.Contains(fullNewPath))
                {
                    job.Status = RenameStatus.Conflict;
                    job.Message = "Namenskonflikt: Mehrere Dateien erhalten denselben Namen!";
                }
                else if (!targetIsSourceFile && File.Exists(fullNewPath))
                {
                    job.Status = RenameStatus.Conflict;
                    job.Message = "Zieldatei existiert bereits auf dem Datenträger!";
                }
                else if (sameDirectory && sameNameExactly)
                {
                    job.Status = RenameStatus.Warning;
                    job.Message = "Dateiname und Zielpfad sind unverändert.";
                }
                else if (targetIsSourceFile)
                {
                    job.Status = RenameStatus.Ok;
                    job.Message = "Nur Groß-/Kleinschreibung ändert sich (zweistufige Umbenennung).";
                }
                else
                {
                    job.Status = RenameStatus.Ok;
                }

                targetPathsSeen.Add(fullNewPath);
            }
            else
            {
                job.Status = RenameStatus.Warning;
                job.NewFileName = file.FileName;
                job.Message = "Keine passende Episode in der Liste vorhanden.";
            }

            jobs.Add(job);
        }

        return jobs;
    }

    /// <summary>
    /// Führt alle Jobs mit Status <see cref="RenameStatus.Ok"/> aus.
    /// <para>
    /// Jeder Job läuft auf einem Thread-Pool-Thread und wird awaited, damit der UI-Thread (Blazor-Circuit) zwischen den
    /// Dateien frei bleibt und Fortschritt/Abbrechen-Klicks verarbeitet werden. Abgebrochen wird kooperativ
    /// ZWISCHEN zwei Jobs, ein laufender Job (Video + Sidecars) wird immer vollständig beendet, damit keine Datei
    /// halb umbenannt zurückbleibt. Bei Abbruch wird kein Fehler geworfen, sondern das Teilergebnis mit
    /// <see cref="RenameExecutionResult.WasCancelled"/> geliefert - so lassen sich die bereits erfolgten Umbenennungen
    /// weiterhin im Undo-Verlauf festhalten.
    /// </para>
    /// </summary>
    public async Task<RenameExecutionResult> ExecuteRenamesAsync(
        IEnumerable<RenameJob> jobs,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var executableJobs = jobs.Where(j => j.Status == RenameStatus.Ok).ToList();
        var result = new RenameExecutionResult();
        int total = executableJobs.Count;
        int current = 0;

        foreach (var job in executableJobs)
        {
            if (ct.IsCancellationRequested)
            {
                result.WasCancelled = true;
                break;
            }

            // Bewusst CancellationToken.None: einmal gestartet, wird der Job vollständig abgeschlossen.
            // Die Jobs laufen nacheinander, 'result' wird daher nie gleichzeitig verändert.
            await Task.Run(() => ExecuteJob(job, result), CancellationToken.None);

            current++;
            progress?.Report((int)((double)current / total * 100));
        }

        return result;
    }

    private static void ExecuteJob(RenameJob job, RenameExecutionResult result)
    {
        try
        {
            // Zielverzeichnis anlegen falls noch nicht existent
            if (!Directory.Exists(job.TargetDirectory))
            {
                // Neu angelegte Ordner merken: ein späteres Undo räumt genau diese wieder auf
                FileMoveHelper.CreateDirectoryTracked(job.TargetDirectory, result.CreatedDirectories);
            }

            // Hauptvideodatei umbenennen / verschieben. Exakt identische Pfade sind nichts zu tun;
            // reine Groß-/Kleinschreibungs-Änderungen übernimmt FileMoveHelper zweistufig.
            if (!job.OriginalFullPath.Equals(job.NewFullPath, StringComparison.Ordinal))
            {
                FileMoveHelper.MoveFile(job.OriginalFullPath, job.NewFullPath);
                result.SuccessfulRenames.Add((job.OriginalFullPath, job.NewFullPath));
            }

            // Sidecar-Dateien umbenennen
            foreach (var sidecar in job.CompanionRenames)
            {
                if (File.Exists(sidecar.OriginalPath) && !sidecar.OriginalPath.Equals(sidecar.NewPath, StringComparison.Ordinal))
                {
                    FileMoveHelper.MoveFile(sidecar.OriginalPath, sidecar.NewPath);
                    result.SuccessfulRenames.Add((sidecar.OriginalPath, sidecar.NewPath));
                }
            }

            job.Status = RenameStatus.Done;
            job.Message = "Erfolgreich umbenannt";
            result.SuccessCount++;
        }
        catch (Exception ex)
        {
            job.Status = RenameStatus.Error;
            job.Message = $"Fehler: {ex.Message}";
            result.Errors.Add((job.OriginalFullPath, ex.Message));
        }
    }

    public static string ReplaceGermanUmlauts(string text)
    {
        return text
            .Replace("ä", "ae")
            .Replace("ö", "oe")
            .Replace("ü", "ue")
            .Replace("Ä", "Ae")
            .Replace("Ö", "Oe")
            .Replace("Ü", "Ue")
            .Replace("ß", "ss");
    }

    public static ParsedSceneInfo ParseSceneFileName(string fileName)
    {
        var withoutExt = Path.GetFileNameWithoutExtension(fileName);
        var info = new ParsedSceneInfo { Original = fileName };

        // Staffel & Episode finden
        var match = SeasonEpisodeRegex.Match(withoutExt);
        if (match.Success)
        {
            string secondGroup;
            if (match.Groups["s"].Success)
            {
                info.Season = int.Parse(match.Groups["s"].Value);
                info.Episode = int.Parse(match.Groups["e"].Value);
                secondGroup = "e2";
            }
            else
            {
                info.Season = int.Parse(match.Groups["s2"].Value);
                info.Episode = int.Parse(match.Groups["e3"].Value);
                secondGroup = "e4";
            }

            // Doppelfolge: nur wenn die zweite Nummer wirklich größer als die erste ist
            if (match.Groups[secondGroup].Success
                && int.Parse(match.Groups[secondGroup].Value) > info.Episode)
            {
                info.SecondEpisode = int.Parse(match.Groups[secondGroup].Value);
            }

            // Serienname ist üblicherweise der Teil VOR dem S01E01
            var titlePart = withoutExt[..match.Index].Trim('.', ' ', '_', '-');
            titlePart = titlePart.Replace('.', ' ').Replace('_', ' ');
            info.CleanTitle = MultipleWhitespaceRegex.Replace(titlePart, " ").Trim();
        }
        else
        {
            // Keine explizite S01E01 gefunden -> Tags säubern
            var cleaned = SceneTagsRegex.Replace(withoutExt, " ");

            // Release-Gruppe ('-GROUP') nur entfernen, wenn Scene-Tags gefunden wurden;
            // sonst würde bei 'Spider-Man' oder 'Warehouse-13' ein Teil des Titels abgeschnitten.
            if (SceneTagsRegex.IsMatch(withoutExt))
            {
                cleaned = ReleaseGroupRegex.Replace(cleaned.TrimEnd(), "");
            }

            cleaned = cleaned.Replace('.', ' ').Replace('_', ' ');
            info.CleanTitle = MultipleWhitespaceRegex.Replace(cleaned, " ").Trim();
        }

        return info;
    }

    public static List<MediaFile> SmartSortFiles(IEnumerable<MediaFile> files)
    {
        return files.OrderBy(f =>
        {
            var info = ParseSceneFileName(f.FileName);
            return (info.Season ?? 1, info.Episode ?? int.MaxValue, f.FileName);
        }).ToList();
    }

    public static List<MediaFile> AutoMatchFilesToEpisodes(List<MediaFile> files, List<Episode> episodes)
    {
        var matched = new List<MediaFile>();
        var remainingFiles = new List<MediaFile>(files);

        var parsedFiles = files.Select(f => new
        {
            File = f,
            Info = ParseSceneFileName(f.FileName)
        }).ToList();

        foreach (var ep in episodes)
        {
            var match = parsedFiles.FirstOrDefault(p => remainingFiles.Contains(p.File) && p.Info.Episode == ep.EpisodeNumber);
            if (match != null)
            {
                matched.Add(match.File);
                remainingFiles.Remove(match.File);
            }
        }

        matched.AddRange(remainingFiles);
        return matched;
    }
}

public class ParsedSceneInfo
{
    public string Original { get; set; } = string.Empty;
    public string CleanTitle { get; set; } = string.Empty;
    public int? Season { get; set; }
    public int? Episode { get; set; }

    /// <summary>Zweite Episodennummer bei Doppelfolgen (z. B. 2 bei S01E01E02), sonst null.</summary>
    public int? SecondEpisode { get; set; }
}

public class RenameExecutionResult
{
    public int SuccessCount { get; set; }

    /// <summary>True, wenn der Vorgang über das CancellationToken vorzeitig beendet wurde (Teilergebnis).</summary>
    public bool WasCancelled { get; set; }

    /// <summary>Verzeichnisse (z. B. 'Season 01'), die der Vorgang neu angelegt hat - für das Undo.</summary>
    public List<string> CreatedDirectories { get; set; } = [];
    public List<(string OldPath, string NewPath)> SuccessfulRenames { get; set; } = [];
    public List<(string File, string Error)> Errors { get; set; } = [];
}
