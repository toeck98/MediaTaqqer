using System.Globalization;

namespace MediaTaqqer.Core.FileSystem;

/// <summary>Inhalt des Papierkorbs einer Freigabe.</summary>
public sealed record RecycleBinContent(FileRoot Root, int FileCount, long Bytes);

/// <summary>
/// Papierkorb je Freigabe: <c>.mediataqqer-papierkorb/2026-12-24/Pfad/in/der/Freigabe.mkv</c>. Er liegt in der Freigabe
/// selbst, damit Wegwerfen auch bei großen Dateien nur ein Umbenennen ist. Der Tag im Ordnernamen bestimmt die
/// Aufbewahrung, unabhängig vom Alter der Datei.
/// </summary>
public sealed class RecycleBin(IFileAccessPolicy policy, FileOperations fileOperations, TimeProvider? timeProvider = null)
{
    public const string FolderName = ".mediataqqer-papierkorb";
    private const string DayFormat = "yyyy-MM-dd";

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>Gehört der Ordner zum Papierkorb? Scans lassen ihn aus.</summary>
    public static bool IsRecycleBin(string directoryPath) => Path.GetFileName(directoryPath).Equals(FolderName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Verschiebt eine Datei in den Papierkorb und liefert ihren neuen Pfad. Mit Journal ist das über den Verlauf umkehrbar.</summary>
    /// <exception cref="FileAccessDeniedException">Die Datei liegt außerhalb der Freigaben oder ist schreibgeschützt.</exception>
    public string Discard(string filePath, IChangeJournal? journal = null)
    {
        policy.EnsureAllowed(filePath, FileAccessKind.Write);
        var fullPath = PathText.Normalize(filePath);
        var root = policy.Roots.Where(r => PathText.IsEqualOrBelow(fullPath, r.FullPath)).MaxBy(r => r.FullPath.Length)
                   ?? throw new FileAccessDeniedException("Die Datei liegt in keiner Freigabe.");

        var binPath = Path.Combine(root.FullPath, FolderName);
        var today = _timeProvider.GetLocalNow().ToString(DayFormat, CultureInfo.InvariantCulture);
        var target = GetFreePath(Path.Combine(binPath, today, Path.GetRelativePath(root.FullPath, fullPath)));

        policy.EnsureAllowed(target, FileAccessKind.Write);

        // Ohne Journal: Ein Zurücknehmen soll den leeren Papierkorb nicht mit abbauen
        fileOperations.CreateDirectoryTracked(Path.GetDirectoryName(target)!, []);
        HideFromMediaServers(binPath);
        fileOperations.MoveFile(fullPath, target, journal);
        return target;
    }

    /// <summary>Leert Tage, die älter sind als die Aufbewahrung. Liefert, wie viele Dateien endgültig gelöscht wurden.</summary>
    public int Purge(int retentionDays) => DeleteDays(DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime).AddDays(-retentionDays));

    /// <summary>Löscht den gesamten Inhalt endgültig.</summary>
    public int Empty() => DeleteDays(DateOnly.MaxValue);

    /// <summary>Belegung je Freigabe, leere Papierkörbe fehlen.</summary>
    public List<RecycleBinContent> GetContents()
    {
        var contents = new List<RecycleBinContent>();
        foreach (var root in policy.Roots)
        {
            var files = GetDayFolders(root).SelectMany(d => EnumerateFiles(d.Path)).ToList();
            if (files.Count > 0) contents.Add(new RecycleBinContent(root, files.Count, files.Sum(f => f.Length)));
        }

        return contents;
    }

    private int DeleteDays(DateOnly before)
    {
        var deleted = 0;
        foreach (var root in policy.Roots.Where(r => !r.ReadOnly))
        {
            foreach (var (path, day) in GetDayFolders(root).Where(d => d.Day < before))
            {
                policy.EnsureAllowed(path, FileAccessKind.Write);
                var count = EnumerateFiles(path).Count();
                Directory.Delete(path, recursive: true);
                deleted += count;
            }
        }

        return deleted;
    }

    /// <summary>Nur Ordner, die wir selbst nach einem Tag benannt haben. Alles andere darin rührt niemand an.</summary>
    private static List<(string Path, DateOnly Day)> GetDayFolders(FileRoot root)
    {
        var bin = new DirectoryInfo(Path.Combine(root.FullPath, FolderName));
        if (!bin.Exists || bin.LinkTarget != null) return [];

        return bin.EnumerateDirectories()
            .Where(d => d.LinkTarget == null)
            .Select(d => (d.FullName, IsDay: DateOnly.TryParseExact(d.Name, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day), day))
            .Where(d => d.IsDay)
            .Select(d => (d.FullName, d.day))
            .ToList();
    }

    private static IEnumerable<FileInfo> EnumerateFiles(string path) =>
        new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 });

    /// <summary>Jellyfin übergeht Ordner, in denen eine leere Datei <c>.ignore</c> liegt.</summary>
    private static void HideFromMediaServers(string binPath)
    {
        var marker = Path.Combine(binPath, ".ignore");
        if (!File.Exists(marker)) File.WriteAllBytes(marker, []);
    }

    private static string GetFreePath(string path)
    {
        if (!Path.Exists(path)) return path;

        var withoutExtension = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        for (var i = 2; ; i++)
        {
            var candidate = $"{withoutExtension} ({i}){Path.GetExtension(path)}";
            if (!Path.Exists(candidate)) return candidate;
        }
    }
}
