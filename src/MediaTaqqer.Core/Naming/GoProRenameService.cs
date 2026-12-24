using System.Text.RegularExpressions;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Results;

namespace MediaTaqqer.Core.Naming;

public partial class GoProRenameService(FileOperations fileOperations, IFileAccessPolicy policy)
{
    // Erkennt GoPro-Dateinamen aller Generationen:
    //   GOPR1234.mp4              - Hero 3 bis Hero 5: erstes Kapitel (Kapitel 0)
    //   GP011234.mp4, GP021234    - Hero 3 bis Hero 5: Fortsetzungs-Kapitel (Kapitel 01, 02, ...)
    //   GH011234.mp4, GH021234    - ab Hero 6 (HEVC): GH + Kapitel (2 Stellen) + Clipnummer (4 Stellen)
    //   GX011234.mp4, GX021234    - ab Hero 6 (AVC / Hero 11+ Standard): GX + Kapitel + Clipnummer
    [GeneratedRegex(@"^(?:GOPR|(?:GP|GH|GX)(?<chapter>\d{2}))(?<clip>\d{4})\.mp4$", RegexOptions.IgnoreCase)]
    private static partial Regex GoProFileRegex();

    public List<GoProRenameItem> PlanGoProRename(string folderPath, string baseName)
    {
        var result = new List<GoProRenameItem>();
        if (!policy.IsAccessibleFolder(folderPath) || string.IsNullOrWhiteSpace(baseName))
            return result;

        // "*" + Endungsfilter statt "*.mp4": GoPro schreibt '.MP4' in Großbuchstaben,
        // der Suchmuster-Vergleich ist auf case-sensitiven Dateisystemen (Linux) sonst unvollständig.
        var files = Directory.GetFiles(folderPath)
            .Where(f => Path.GetExtension(f).Equals(".mp4", StringComparison.OrdinalIgnoreCase));
        var goproFiles = new List<(string FullPath, string FileName, string ClipNumber, int Chapter)>();

        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            var match = GoProFileRegex().Match(fileName);
            if (match.Success)
            {
                var clipNum = match.Groups["clip"].Value;
                var chapter = match.Groups["chapter"].Success
                    ? int.Parse(match.Groups["chapter"].Value)
                    : 0; // GOPR hat keine Kapitelnummer = erstes Kapitel

                goproFiles.Add((file, fileName, clipNum, chapter));
            }
        }

        // Sortiere erst nach Clip-Nummer, dann nach Kapitel (GOPR = 0, GP01/GH01/GX01 = 1, 02 = 2 ...)
        var ordered = goproFiles
            .OrderBy(f => f.ClipNumber, StringComparer.Ordinal)
            .ThenBy(f => f.Chapter)
            .ThenBy(f => f.FileName, StringComparer.OrdinalIgnoreCase)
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

    public async Task<GoProRenameResult> ExecuteGoProRenameAsync(
        IEnumerable<GoProRenameItem> items,
        IProgress<int>? progress = null,
        CancellationToken ct = default,
        IChangeJournal? journal = null)
    {
        return await Task.Run(() =>
        {
            var list = items.ToList();
            var result = new GoProRenameResult();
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
                        // MoveFile überschreibt nie: existiert das Ziel bereits, wird eine IOException gemeldet.
                        fileOperations.MoveFile(item.OriginalPath, item.NewPath, journal);
                        result.RenamedFiles.Add((item.OriginalPath, item.NewPath));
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

/// <summary>Ergebnis des GoPro-Renames inkl. der tatsächlich umbenannten Dateien (für das Undo).</summary>
public class GoProRenameResult : BatchResult
{
    /// <summary>(ursprünglicher Pfad, neuer Pfad) je erfolgreich umbenannter Datei.</summary>
    public List<(string OldPath, string NewPath)> RenamedFiles { get; set; } = [];
}

public class GoProRenameItem
{
    public string OriginalPath { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string NewFileName { get; set; } = string.Empty;
    public string NewPath { get; set; } = string.Empty;
}
