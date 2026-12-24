using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Naming;

public partial class RenameService(FileOperations fileOperations)
{
    // Wortgrenzen per Lookaround statt \b: '_' zählt bei \b als Wortzeichen, sodass Tags in
    // 'Show_1080p_x264' nicht erkannt würden. Hier begrenzen nur Buchstaben/Ziffern ein Tag,
    // dadurch bleiben Titel wie 'Warehouse 13' oder '1923' unangetastet ('x264' trifft nicht 'Box2640').
    /// <summary>
    /// Berechnet für jede Zuordnung den neuen Namen. Dateien ohne Folge sind nie ausführbar.
    /// Konflikte werden für den ganzen Stapel gemeinsam geprüft (siehe <see cref="RenameBatch"/>).
    /// </summary>
    public List<RenameJob> GeneratePreview(
        IReadOnlyList<EpisodeAssignment> assignments,
        SeriesProfile profile)
    {
        var jobs = new List<RenameJob>();

        // Namensmuster für Serien/Dokus; leer = Jellyfin-Standard. Filme verwenden immer 'Titel (Jahr)'.
        var pattern = string.IsNullOrWhiteSpace(profile.NamingPattern)
            ? SeriesProfile.DefaultNamingPattern
            : profile.NamingPattern;
        string? patternError = null;
        if (profile.Type != MediaType.Film)
        {
            NamingPatternFormatter.TryValidate(pattern, out patternError);
        }

        foreach (var assignment in assignments)
        {
            var file = assignment.File;
            var episode = assignment.Episode;
            var isFilm = profile.Type == MediaType.Film;

            var job = new RenameJob
            {
                SourceFile = file,
                TargetEpisode = episode,
                IsFilm = isFilm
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

            if (isFilm && string.IsNullOrWhiteSpace(profile.SeriesName))
            {
                job.Status = RenameStatus.Warning;
                job.NewFileName = file.FileName;
                job.Message = "Es ist noch kein Filmtitel eingetragen.";
            }
            else if (isFilm || episode != null)
            {
                string newName;
                if (isFilm)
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
                        Episode: episode!.EpisodeNumber,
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

                newName = FileNameSanitizer.SanitizeTitle(newName);
                job.NewFileName = newName;

                // Sidecar-Renames berechnen
                var newBaseName = Path.GetFileNameWithoutExtension(newName);
                var oldBaseName = Path.GetFileNameWithoutExtension(file.FileName);

                foreach (var companion in profile.SyncCompanionFiles ? file.CompanionFiles : [])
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
                // Dieselbe Datei, wenn Verzeichnis und Name ohne Beachtung der Groß-/Kleinschreibung gleich sind.
                // Ein reiner Case-Change ('show.mkv' -> 'Show.mkv') ist daher weder ein Konflikt
                // (die "Zieldatei" ist die Quelldatei selbst) noch "unverändert".
                var sameDirectory = targetDir.Equals(file.DirectoryPath, StringComparison.OrdinalIgnoreCase);
                var sameNameIgnoringCase = newName.Equals(file.FileName, StringComparison.OrdinalIgnoreCase);
                var sameNameExactly = newName.Equals(file.FileName, StringComparison.Ordinal);
                var targetIsSourceFile = sameDirectory && sameNameIgnoringCase;

                if (sameDirectory && sameNameExactly)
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
            }
            else
            {
                job.Status = RenameStatus.Warning;
                job.NewFileName = file.FileName;
                job.Message = assignment.Reason ?? "Dieser Datei ist keine Folge zugeordnet.";
            }

            jobs.Add(job);
        }

        RenameBatch.MarkConflicts(jobs);
        return jobs;
    }

    /// <summary>
    /// Führt alle Jobs mit Status <see cref="RenameStatus.Ok"/> aus.
    /// <para>
    /// Jeder Job läuft auf einem Thread-Pool-Thread und wird awaited, damit der UI-Thread (Blazor-Circuit) zwischen den
    /// Dateien frei bleibt und Fortschritt/Abbrechen-Klicks verarbeitet werden. Abgebrochen wird kooperativ
    /// ZWISCHEN zwei Jobs, ein laufender Job (Video + Sidecars) wird immer vollständig beendet, damit keine Datei
    /// halb umbenannt zurückbleibt. Belegt eine Datei den Zielnamen einer anderen, läuft sie zuerst; tauschen Dateien
    /// ihre Namen im Ring, laufen sie gemeinsam über Zwischennamen. Bei Abbruch wird kein Fehler geworfen, sondern das Teilergebnis mit
    /// <see cref="RenameExecutionResult.WasCancelled"/> geliefert - so lassen sich die bereits erfolgten Umbenennungen
    /// weiterhin im Undo-Verlauf festhalten.
    /// </para>
    /// </summary>
    public async Task<RenameExecutionResult> ExecuteRenamesAsync(
        IEnumerable<RenameJob> jobs,
        IProgress<int>? progress = null,
        CancellationToken ct = default,
        IChangeJournal? journal = null)
    {
        var executableJobs = jobs.Where(j => j.Status == RenameStatus.Ok).ToList();
        var result = new RenameExecutionResult();
        int total = executableJobs.Count;
        int current = 0;

        foreach (var group in RenameBatch.OrderForExecution(executableJobs))
        {
            if (ct.IsCancellationRequested)
            {
                result.WasCancelled = true;
                break;
            }

            // Bewusst CancellationToken.None: einmal gestartet, wird die Gruppe vollständig abgeschlossen.
            // Die Gruppen laufen nacheinander, 'result' wird daher nie gleichzeitig verändert.
            await Task.Run(() => ExecuteGroup(group, result, journal), CancellationToken.None);

            current += group.Count;
            progress?.Report((int)((double)current / total * 100));
        }

        return result;
    }

    /// <summary>
    /// Führt einen Job oder einen Ring aus mehreren Jobs ganz oder gar nicht aus: Scheitert ein Schritt,
    /// werden die bereits erledigten Schritte der Gruppe zurückgenommen.
    /// </summary>
    private void ExecuteGroup(IReadOnlyList<RenameJob> group, RenameExecutionResult result, IChangeJournal? journal)
    {
        var done = new List<(string OldPath, string NewPath, long ChangeId)>();
        var createdDirectories = new List<string>();
        var currentJob = group[0];

        try
        {
            var moves = new List<(RenameJob Job, string Source, string Target)>();
            foreach (var job in group)
            {
                currentJob = job;
                if (!File.Exists(job.OriginalFullPath))
                {
                    throw new FileNotFoundException("Die Datei ist nicht mehr vorhanden.", job.OriginalFullPath);
                }

                // Exakt identische Pfade sind nichts zu tun; eine inzwischen fehlende Begleitdatei ist kein Fehler.
                moves.AddRange(RenameBatch.MovesOf(job)
                    .Where(m => !m.Source.Equals(m.Target, StringComparison.Ordinal) && File.Exists(m.Source))
                    .Select(m => (job, m.Source, m.Target)));
            }

            if (group.Count > 1)
            {
                // Ring: erst alle Quellen auf freie Zwischennamen, dann auf die Zielnamen.
                for (var i = 0; i < moves.Count; i++)
                {
                    var (job, source, target) = moves[i];
                    currentJob = job;
                    var parked = FileOperations.GetFreeTempPath(source);
                    done.Add((source, parked, fileOperations.MoveFile(source, parked, journal)));
                    moves[i] = (job, parked, target);
                }
            }

            foreach (var (job, source, target) in moves)
            {
                currentJob = job;
                if (!Directory.Exists(job.TargetDirectory))
                {
                    // Neu angelegte Ordner merken: ein späteres Undo räumt genau diese wieder auf
                    fileOperations.CreateDirectoryTracked(job.TargetDirectory, createdDirectories, journal);
                }

                // Reine Groß-/Kleinschreibungs-Änderungen übernimmt FileOperations zweistufig.
                done.Add((source, target, fileOperations.MoveFile(source, target, journal)));
            }

            foreach (var job in group)
            {
                job.Status = RenameStatus.Done;
                job.Message = "Erfolgreich umbenannt";
            }

            result.SuccessCount += group.Count;
            result.SuccessfulRenames.AddRange(done.Select(d => (d.OldPath, d.NewPath)));
            result.CreatedDirectories.AddRange(createdDirectories);
        }
        catch (Exception ex)
        {
            var stranded = RollBack(done, createdDirectories, journal);
            // Was sich nicht zurücknehmen ließ, bleibt im Verlauf und damit über 'Rückgängig' erreichbar.
            result.SuccessfulRenames.AddRange(stranded);

            foreach (var job in group)
            {
                var message = job == currentJob
                    ? ex.Message
                    : $"Nicht ausgeführt, weil '{currentJob.OriginalFileName}' gescheitert ist: {ex.Message}";
                if (stranded.Count > 0)
                {
                    message += $" Nicht zurückgenommen: {string.Join(", ", stranded.Select(s => $"'{s.NewPath}'"))}";
                }

                job.Status = RenameStatus.Error;
                job.Message = $"Fehler: {message}";
                result.Errors.Add((job.OriginalFullPath, message));
            }
        }
    }

    /// <summary>Nimmt erledigte Schritte in umgekehrter Reihenfolge zurück und liefert die, bei denen das misslang.</summary>
    private List<(string OldPath, string NewPath)> RollBack(
        List<(string OldPath, string NewPath, long ChangeId)> done,
        List<string> createdDirectories,
        IChangeJournal? journal)
    {
        var stranded = new List<(string OldPath, string NewPath)>();
        foreach (var step in done.AsEnumerable().Reverse())
        {
            try
            {
                fileOperations.MoveFile(step.NewPath, step.OldPath);
                journal?.Discard(step.ChangeId);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                stranded.Insert(0, (step.OldPath, step.NewPath));
            }
        }

        foreach (var directory in createdDirectories.AsEnumerable().Reverse())
        {
            try
            {
                fileOperations.DeleteDirectoryIfEmpty(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Gesperrt: Der Ordner bleibt stehen, es geht nichts verloren.
            }
        }

        return stranded;
    }

    /// <summary>Sperrt alles, was sich gegenseitig oder vorhandene Dateien überschreiben würde.</summary>
    public static void MarkConflicts(IReadOnlyList<RenameJob> jobs) => RenameBatch.MarkConflicts(jobs);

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

    /// <summary>Kurzfassung des <see cref="ReleaseNameParser"/> für die Umbenennen-Seite.</summary>
    public static ParsedSceneInfo ParseSceneFileName(string fileName)
    {
        var name = ReleaseNameParser.Parse(fileName);
        var episodes = name.Episodes.Count > 0 ? name.Episodes : name.AbsoluteEpisodes;
        return new ParsedSceneInfo
        {
            Original = fileName,
            CleanTitle = name.Year != null && !name.IsEpisode ? $"{name.Title} {name.Year}" : name.Title,
            Season = name.Season,
            Episode = episodes.Count > 0 ? episodes[0] : null,
            SecondEpisode = episodes.Count > 1 ? episodes[^1] : null
        };
    }

    public static List<MediaFile> SmartSortFiles(IEnumerable<MediaFile> files)
    {
        return files.OrderBy(f =>
        {
            var info = ParseSceneFileName(f.FileName);
            return (info.Season ?? 1, info.Episode ?? int.MaxValue, f.FileName);
        }).ToList();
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
