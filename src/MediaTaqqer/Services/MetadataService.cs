using System.Diagnostics;
using System.Text;
using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public class MetadataService
{
    private readonly SettingsService _settingsService;
    private readonly MkvToolService _mkvToolService;

    public MetadataService(SettingsService settingsService, MkvToolService mkvToolService)
    {
        _settingsService = settingsService;
        _mkvToolService = mkvToolService;
    }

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
        var currentDateTime = startDateTime;

        for (int i = 0; i < total; i++)
        {
            if (ct.IsCancellationRequested) break;
            var file = fileList[i];

            try
            {
                // 1. Dateisystem-Zeitstempel
                if (updateFilesystem && File.Exists(file.FullPath))
                {
                    File.SetCreationTime(file.FullPath, currentDateTime);
                    File.SetLastWriteTime(file.FullPath, currentDateTime);
                }

                // 2. Interne Header-Zeitstempel
                if (updateHeaders && File.Exists(file.FullPath))
                {
                    var ext = file.Extension.ToLowerInvariant();
                    if (ext == ".mkv")
                    {
                        await UpdateMkvDateHeaderAsync(file.FullPath, currentDateTime, ct);
                    }
                    else if (ext == ".mp4")
                    {
                        await UpdateMp4DateHeaderAsync(file.FullPath, currentDateTime, ct);
                    }
                }

                result.ProcessedFiles.Add((file.FullPath, currentDateTime));
                result.SuccessCount++;
            }
            catch (Exception ex)
            {
                result.Errors.Add((file.FullPath, ex.Message));
            }

            if (sequential)
            {
                currentDateTime = currentDateTime.AddMinutes(1);
            }

            progress?.Report((int)((double)(i + 1) / total * 100));
        }

        return result;
    }

    public async Task<int> SetTitlesFromFileNameAsync(
        IEnumerable<MediaFile> files,
        bool replaceUmlauts = false,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var fileList = files.ToList();
            int successCount = 0;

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

                    using var tagFile = TagLib.File.Create(file.FullPath);
                    tagFile.Tag.Title = baseName;
                    tagFile.Save();
                    file.MetadataTitle = baseName;
                    successCount++;
                }
                catch
                {
                    // Fehler beim Schreiben der Tags abfangen
                }

                progress?.Report((int)((double)(i + 1) / fileList.Count * 100));
            }

            return successCount;
        }, ct);
    }

    public async Task<int> ClearTitlesAsync(
        IEnumerable<MediaFile> files,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var fileList = files.ToList();
            int successCount = 0;

            for (int i = 0; i < fileList.Count; i++)
            {
                if (ct.IsCancellationRequested) break;
                var file = fileList[i];

                try
                {
                    using var tagFile = TagLib.File.Create(file.FullPath);
                    tagFile.Tag.Title = null;
                    tagFile.Save();
                    file.MetadataTitle = null;
                    successCount++;
                }
                catch
                {
                    // Fehler abfangen
                }

                progress?.Report((int)((double)(i + 1) / fileList.Count * 100));
            }

            return successCount;
        }, ct);
    }

    public async Task<MediaMetadataInfo?> ReadMetadataAsync(string filePath)
    {
        return await Task.Run(() =>
        {
            if (!File.Exists(filePath)) return null;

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
            catch
            {
                return null;
            }
        });
    }

    private async Task UpdateMkvDateHeaderAsync(string filePath, DateTime dateTimeUtc, CancellationToken ct)
    {
        var mkvpropeditPath = await _mkvToolService.GetMkvPropEditPathAsync();
        // mkvpropedit --edit info --set date="2026-10-19T13:30:00Z"
        var isoDate = dateTimeUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
        var args = $"\"{filePath}\" --edit info --set date=\"{isoDate}\"";

        var psi = new ProcessStartInfo
        {
            FileName = mkvpropeditPath,
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = new Process { StartInfo = psi };
        process.Start();
        await process.WaitForExitAsync(ct);
    }

    private async Task UpdateMp4DateHeaderAsync(string filePath, DateTime dateTime, CancellationToken ct)
    {
        var settings = await _settingsService.GetSettingsAsync();
        var exifToolPath = settings.ExifToolPath;

        if (!File.Exists(exifToolPath))
        {
            var localPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, exifToolPath);
            if (File.Exists(localPath)) exifToolPath = localPath;
            else return; // ExifTool nicht vorhanden -> überspringen
        }

        // ExifTool Format: "YYYY:MM:DD HH:MM:SS"
        var formattedDate = dateTime.ToString("yyyy:MM:dd HH:mm:ss");
        var args = $"-overwrite_original -CreateDate=\"{formattedDate}\" -ModifyDate=\"{formattedDate}\" -TrackCreateDate=\"{formattedDate}\" -MediaCreateDate=\"{formattedDate}\" \"{filePath}\"";

        var psi = new ProcessStartInfo
        {
            FileName = exifToolPath,
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = new Process { StartInfo = psi };
        process.Start();
        await process.WaitForExitAsync(ct);
    }
}

public class DateModificationResult
{
    public int SuccessCount { get; set; }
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
