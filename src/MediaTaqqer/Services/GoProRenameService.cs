using System.Text.RegularExpressions;
using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public partial class GoProRenameService
{
    // Erkennt GoPro Standard-Dateien (z.B. GOPR1234.mp4) und Fortsetzungs-Kapitel (GP011234.mp4, GP021234.mp4)
    [GeneratedRegex(@"^(?:GOPR|GP\d{2})(\d{4})\.mp4$", RegexOptions.IgnoreCase)]
    private static partial Regex GoProFileRegex();

    public List<GoProRenameItem> PlanGoProRename(string folderPath, string baseName)
    {
        var result = new List<GoProRenameItem>();
        if (!Directory.Exists(folderPath) || string.IsNullOrWhiteSpace(baseName))
            return result;

        var files = Directory.GetFiles(folderPath, "*.mp4");
        var goproFiles = new List<(string FullPath, string FileName, string ClipNumber, int Chapter)>();

        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            var match = GoProFileRegex().Match(fileName);
            if (match.Success)
            {
                var clipNum = match.Groups[1].Value;
                int chapter = 0;
                if (fileName.StartsWith("GP", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(fileName.Substring(2, 2), out chapter);
                }

                goproFiles.Add((file, fileName, clipNum, chapter));
            }
        }

        // Sortiere erst nach Clip-Nummer, dann nach Kapitel (GOPR = 0, GP01 = 1, GP02 = 2...)
        var ordered = goproFiles
            .OrderBy(f => f.ClipNumber)
            .ThenBy(f => f.Chapter)
            .ToList();

        int counter = 1;
        foreach (var f in ordered)
        {
            var newFileName = $"{baseName} #{counter++}.mp4";
            result.Add(new GoProRenameItem
            {
                OriginalPath = f.FullPath,
                OriginalFileName = f.FileName,
                NewFileName = newFileName,
                NewPath = Path.Combine(folderPath, newFileName)
            });
        }

        return result;
    }

    public async Task<BatchResult> ExecuteGoProRenameAsync(
        IEnumerable<GoProRenameItem> items,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var list = items.ToList();
            var result = new BatchResult();
            for (int i = 0; i < list.Count; i++)
            {
                if (ct.IsCancellationRequested) break;
                var item = list[i];

                try
                {
                    if (!File.Exists(item.OriginalPath))
                    {
                        result.Errors.Add((item.OriginalPath, "Quelldatei existiert nicht mehr."));
                    }
                    else if (!item.OriginalPath.Equals(item.NewPath, StringComparison.OrdinalIgnoreCase))
                    {
                        // File.Move überschreibt nie: existiert das Ziel bereits, wird eine IOException gemeldet.
                        File.Move(item.OriginalPath, item.NewPath);
                        result.SuccessCount++;
                    }
                }
                catch (Exception ex)
                {
                    result.Errors.Add((item.OriginalPath, ex.Message));
                }

                progress?.Report((int)((double)(i + 1) / list.Count * 100));
            }
            return result;
        }, ct);
    }
}

public class GoProRenameItem
{
    public string OriginalPath { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string NewFileName { get; set; } = string.Empty;
    public string NewPath { get; set; } = string.Empty;
}
