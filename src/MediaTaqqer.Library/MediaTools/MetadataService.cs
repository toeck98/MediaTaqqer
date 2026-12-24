using System.Globalization;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Core.Results;
using MediaTaqqer.Library.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace MediaTaqqer.Library.MediaTools;

public class MetadataService
{
    private readonly SettingsService _settingsService;
    private readonly MkvToolService _mkvToolService;
    private readonly IProcessRunner _processRunner;
    private readonly IFileAccessPolicy _policy;
    private readonly ILogger<MetadataService> _logger;

    public MetadataService(
        SettingsService settingsService,
        MkvToolService mkvToolService,
        IProcessRunner processRunner,
        IFileAccessPolicy policy,
        ILogger<MetadataService>? logger = null)
    {
        _settingsService = settingsService;
        _mkvToolService = mkvToolService;
        _processRunner = processRunner;
        _policy = policy;
        _logger = logger ?? NullLogger<MetadataService>.Instance;
    }

    /// <summary>
    /// Setzt Zeitstempel in Dateiheadern (MKV/MP4) und im Dateisystem.
    /// <para>
    /// Reihenfolge je Datei: ZUERST die Header (mkvpropedit/exiftool schreiben die Datei neu und würden
    /// LastWriteTime überschreiben), DANACH die Dateisystem-Zeitstempel. Schlägt das Schreiben des Headers fehl,
    /// wird die Datei als Fehler gemeldet und das Dateisystem nicht mehr angefasst.
    /// </para>
    /// <para>
    /// Ein Abbruch wirkt zwischen zwei Dateien; ein laufender Schreibvorgang wird nie unterbrochen.
    /// </para>
    /// <para>
    /// <paramref name="startDateTime"/> wird als lokale Zeit interpretiert (Kind <see cref="DateTimeKind.Unspecified"/> gilt als lokal)
    /// und intern einheitlich als UTC weiterverarbeitet.
    /// </para>
    /// </summary>
    public async Task<DateModificationResult> ApplyDatesAsync(
        IEnumerable<MediaFile> files,
        DateTime startDateTime,
        bool sequential = true,
        bool updateFilesystem = true,
        bool updateHeaders = true,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var fileList = files.ToList();
        var result = new DateModificationResult();
        int total = fileList.Count;
        var currentUtc = ToUtc(startDateTime);

        for (int i = 0; i < total; i++)
        {
            if (ct.IsCancellationRequested) break;
            var file = fileList[i];

            try
            {
                _policy.EnsureAllowed(file.FullPath, FileAccessKind.Write);
                if (!File.Exists(file.FullPath))
                {
                    throw new FileNotFoundException("Die Datei wurde nicht gefunden.", file.FullPath);
                }

                // 1. Interne Header-Zeitstempel (schreibt die Datei -> muss vor dem Dateisystem passieren)
                if (updateHeaders)
                {
                    var ext = file.Extension.ToLowerInvariant();
                    if (ext == ".mkv")
                    {
                        await UpdateMkvDateHeaderAsync(file.FullPath, currentUtc);
                    }
                    else if (ext == ".mp4")
                    {
                        await UpdateMp4DateHeaderAsync(file.FullPath, currentUtc);
                    }
                }

                // 2. Dateisystem-Zeitstempel zuletzt, damit sie nicht wieder überschrieben werden
                if (updateFilesystem)
                {
                    File.SetCreationTimeUtc(file.FullPath, currentUtc);
                    File.SetLastWriteTimeUtc(file.FullPath, currentUtc);
                }

                result.ProcessedFiles.Add((file.FullPath, currentUtc));
                result.SuccessCount++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Zeitstempel für {File} konnten nicht gesetzt werden", file.FullPath);
                result.Errors.Add((file.FullPath, ex.Message));
            }

            if (sequential)
            {
                currentUtc = currentUtc.AddMinutes(1);
            }

            progress?.Report((int)((double)(i + 1) / total * 100));
        }

        return result;
    }

    public async Task<BatchResult> SetTitlesFromFileNameAsync(
        IEnumerable<MediaFile> files,
        bool replaceUmlauts = false,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var fileList = files.ToList();
            var result = new BatchResult();

            for (int i = 0; i < fileList.Count; i++)
            {
                if (ct.IsCancellationRequested) break;
                var file = fileList[i];

                try
                {
                    var baseName = Path.GetFileNameWithoutExtension(file.FileName);
                    if (replaceUmlauts)
                    {
                        baseName = RenameService.ReplaceGermanUmlauts(baseName);
                    }

                    _policy.EnsureAllowed(file.FullPath, FileAccessKind.Write);
                    using var tagFile = TagLib.File.Create(file.FullPath);
                    tagFile.Tag.Title = baseName;
                    tagFile.Save();
                    file.MetadataTitle = baseName;
                    result.SuccessCount++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Titel-Tag für {File} konnte nicht geschrieben werden", file.FullPath);
                    result.Errors.Add((file.FullPath, ex.Message));
                }

                progress?.Report((int)((double)(i + 1) / fileList.Count * 100));
            }

            return result;
        }, ct);
    }

    public async Task<BatchResult> ClearTitlesAsync(
        IEnumerable<MediaFile> files,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var fileList = files.ToList();
            var result = new BatchResult();

            for (int i = 0; i < fileList.Count; i++)
            {
                if (ct.IsCancellationRequested) break;
                var file = fileList[i];

                try
                {
                    _policy.EnsureAllowed(file.FullPath, FileAccessKind.Write);
                    using var tagFile = TagLib.File.Create(file.FullPath);
                    tagFile.Tag.Title = null;
                    tagFile.Save();
                    file.MetadataTitle = null;
                    result.SuccessCount++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Titel-Tag von {File} konnte nicht entfernt werden", file.FullPath);
                    result.Errors.Add((file.FullPath, ex.Message));
                }

                progress?.Report((int)((double)(i + 1) / fileList.Count * 100));
            }

            return result;
        }, ct);
    }

    public async Task<MediaMetadataInfo?> ReadMetadataAsync(string filePath)
    {
        return await Task.Run(() =>
        {
            if (_policy.GetDenialReason(filePath, FileAccessKind.Read) != null || !File.Exists(filePath)) return null;

            try
            {
                using var tagFile = TagLib.File.Create(filePath);
                return new MediaMetadataInfo
                {
                    FilePath = filePath,
                    Title = tagFile.Tag.Title,
                    Duration = tagFile.Properties.Duration,
                    VideoWidth = tagFile.Properties.VideoWidth,
                    VideoHeight = tagFile.Properties.VideoHeight,
                    AudioChannels = tagFile.Properties.AudioChannels,
                    AudioSampleRate = tagFile.Properties.AudioSampleRate
                };
            }
            catch (Exception ex)
            {
                // Nur Anzeige-Metadaten: nicht lesbare Dateien erscheinen ohne Titel, werden aber protokolliert.
                _logger.LogWarning(ex, "Metadaten von {File} konnten nicht gelesen werden", filePath);
                return null;
            }
        });
    }

    /// <summary>Interpretiert Unspecified/Local als lokale Zeit und liefert UTC.</summary>
    private static DateTime ToUtc(DateTime value)
    {
        return value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
    }

    private async Task UpdateMkvDateHeaderAsync(string filePath, DateTime dateTimeUtc)
    {
        var mkvpropeditPath = await _mkvToolService.GetMkvPropEditPathAsync();
        // mkvpropedit <datei> --edit info --set date=2026-10-19T13:30:00Z
        var isoDate = dateTimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        var result = await _processRunner.RunAsync(
            mkvpropeditPath,
            [filePath, "--edit", "info", "--set", $"date={isoDate}"]);

        if (!MkvToolService.IsSuccessExitCode(result.ExitCode))
        {
            throw new InvalidOperationException($"mkvpropedit Fehler (ExitCode {result.ExitCode}): {result.ErrorText}");
        }
    }

    private async Task UpdateMp4DateHeaderAsync(string filePath, DateTime dateTimeUtc)
    {
        var exifToolPath = await ResolveExifToolPathAsync();

        // MP4/QuickTime speichert Zeitstempel als UTC. ExifTool schreibt den übergebenen Wert ohne
        // Zeitzonen-Umrechnung (QuickTimeUTC-Option nicht gesetzt), daher wird hier bewusst UTC übergeben.
        var formattedDate = dateTimeUtc.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture);

        var result = await _processRunner.RunAsync(
            exifToolPath,
            [
                "-overwrite_original",
                $"-CreateDate={formattedDate}",
                $"-ModifyDate={formattedDate}",
                $"-TrackCreateDate={formattedDate}",
                $"-MediaCreateDate={formattedDate}",
                filePath
            ]);

        // ExifTool meldet manche Schreibfehler nur über "Error:" auf stderr.
        if (result.ExitCode != 0 || result.StdErr.Contains("Error:", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"ExifTool Fehler (ExitCode {result.ExitCode}): {result.ErrorText}");
        }
    }

    private async Task<string> ResolveExifToolPathAsync()
    {
        var settings = await _settingsService.GetSettingsAsync();
        var configured = settings.ExifToolPath;

        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (File.Exists(configured)) return configured;

            if (!Path.IsPathRooted(configured))
            {
                var localPath = Path.Combine(AppContext.BaseDirectory, configured);
                if (File.Exists(localPath)) return localPath;
            }
        }

        // Fallback: PATH-Umgebungsvariable. Ist ExifTool dort nicht vorhanden, meldet der ProcessRunner
        // einen verständlichen Fehler - die Datei wird dann als fehlgeschlagen gemeldet statt still übersprungen.
        return "exiftool";
    }
}

public class DateModificationResult
{
    public int SuccessCount { get; set; }

    /// <summary>Verarbeitete Dateien mit dem gesetzten Zeitpunkt (UTC).</summary>
    public List<(string File, DateTime Date)> ProcessedFiles { get; set; } = [];
    public List<(string File, string Error)> Errors { get; set; } = [];
}

public class MediaMetadataInfo
{
    public string FilePath { get; set; } = string.Empty;
    public string? Title { get; set; }
    public TimeSpan Duration { get; set; }
    public int VideoWidth { get; set; }
    public int VideoHeight { get; set; }
    public int AudioChannels { get; set; }
    public int AudioSampleRate { get; set; }
}
