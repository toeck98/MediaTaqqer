using System.Text.RegularExpressions;
using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public partial class RenameService
{
    private static readonly Regex SceneTagsRegex = new(
        @"\b(1080p|720p|2160p|4k|uhd|bluray|blu-ray|bdrip|web-dl|webrip|web|hdtv|x264|x265|hevc|avc|h264|h265|10bit|remux|aac|dts|ac3|eac3|ddp?5\.1|truehd|atmos|dl|german|dubbed|synced|proper|repack|rerip)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ReleaseGroupRegex = new(
        @"-[a-zA-Z0-9_]+$",
        RegexOptions.Compiled);

    private static readonly Regex SeasonEpisodeRegex = new(
        @"[sS](\d{1,2})[eE](\d{1,3})(?:-[eE]?(\d{1,3}))?|(\d{1,2})x(\d{1,3})",
        RegexOptions.Compiled);

    public List<RenameJob> GeneratePreview(
        List<MediaFile> files,
        List<Episode> episodes,
        SeriesProfile profile)
    {
        var jobs = new List<RenameJob>();
        var targetPathsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        int count = Math.Max(files.Count, episodes.Count);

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
                    // Serien & Dokus nach Jellyfin Konvention:
                    // SeriesName S01E01 Title.ext
                    var epPadding = profile.EpisodeNumberPadding;
                    var epFormatted = episode.IsDoubleEpisode
                        ? $"E{episode.EpisodeNumber.ToString(new string('0', epPadding))}-E{episode.SecondEpisodeNumber!.Value.ToString(new string('0', epPadding))}"
                        : $"E{episode.EpisodeNumber.ToString(new string('0', epPadding))}";

                    var seasonFormatted = $"S{profile.SeasonNumber:D2}";
                    var titlePart = string.IsNullOrWhiteSpace(episode.Title) ? string.Empty : $" {episode.Title}";

                    newName = $"{profile.SeriesName} {seasonFormatted}{epFormatted}{titlePart}{file.Extension}";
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
                if (targetPathsSeen.Contains(fullNewPath))
                {
                    job.Status = RenameStatus.Conflict;
                    job.Message = "Namenskonflikt: Mehrere Dateien erhalten denselben Namen!";
                }
                else if (File.Exists(fullNewPath) && !fullNewPath.Equals(file.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    job.Status = RenameStatus.Conflict;
                    job.Message = "Zieldatei existiert bereits auf dem Datenträger!";
                }
                else if (newName.Equals(file.FileName, StringComparison.OrdinalIgnoreCase) && targetDir.Equals(file.DirectoryPath, StringComparison.OrdinalIgnoreCase))
                {
                    job.Status = RenameStatus.Warning;
                    job.Message = "Dateiname und Zielpfad sind unverändert.";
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
            if (ct.IsCancellationRequested) break;

            try
            {
                // Zielverzeichnis anlegen falls noch nicht existent
                if (!Directory.Exists(job.TargetDirectory))
                {
                    Directory.CreateDirectory(job.TargetDirectory);
                }

                // Hauptvideodatei umbenennen / verschieben
                if (!job.OriginalFullPath.Equals(job.NewFullPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Move(job.OriginalFullPath, job.NewFullPath);
                    result.SuccessfulRenames.Add((job.OriginalFullPath, job.NewFullPath));
                }

                // Sidecar-Dateien umbenennen
                foreach (var sidecar in job.CompanionRenames)
                {
                    if (File.Exists(sidecar.OriginalPath) && !sidecar.OriginalPath.Equals(sidecar.NewPath, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Move(sidecar.OriginalPath, sidecar.NewPath);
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

            current++;
            progress?.Report((int)((double)current / total * 100));
        }

        return result;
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
            if (match.Groups[1].Success)
            {
                info.Season = int.Parse(match.Groups[1].Value);
                info.Episode = int.Parse(match.Groups[2].Value);
            }
            else if (match.Groups[4].Success)
            {
                info.Season = int.Parse(match.Groups[4].Value);
                info.Episode = int.Parse(match.Groups[5].Value);
            }

            // Serienname ist üblicherweise der Teil VOR dem S01E01
            var titlePart = withoutExt[..match.Index].Trim('.', ' ', '_', '-');
            titlePart = titlePart.Replace('.', ' ').Replace('_', ' ');
            info.CleanTitle = titlePart;
        }
        else
        {
            // Keine explizite S01E01 gefunden -> Tags säubern
            var cleaned = SceneTagsRegex.Replace(withoutExt, " ");
            cleaned = ReleaseGroupRegex.Replace(cleaned, "");
            cleaned = cleaned.Replace('.', ' ').Replace('_', ' ').Trim();
            info.CleanTitle = cleaned;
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
}

public class RenameExecutionResult
{
    public int SuccessCount { get; set; }
    public List<(string OldPath, string NewPath)> SuccessfulRenames { get; set; } = [];
    public List<(string File, string Error)> Errors { get; set; } = [];
}
