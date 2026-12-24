namespace MediaTaqqer.Core.FileSystem;

/// <summary>
/// Prüft einen Ordner, bevor er zur Freigabe wird. Laufwerkswurzeln, Systemordner und das eigene Datenverzeichnis sind
/// ausgeschlossen, damit ein Versehen beim Einrichten nicht das ganze System zum Umbenennen anbietet.
/// </summary>
public static class FileRootGuard
{
    /// <summary>Samt allem darunter gesperrt.</summary>
    private static readonly string[] UnixSystemFolders =
        ["/bin", "/boot", "/dev", "/etc", "/lib", "/lib64", "/proc", "/run", "/sbin", "/sys", "/usr", "/var"];

    /// <summary>Nur der Ordner selbst ist gesperrt, Unterordner sind üblich (z. B. /mnt/nas).</summary>
    private static readonly string[] UnixContainerFolders = ["/home", "/root", "/opt", "/srv", "/mnt", "/tmp"];

    /// <summary>Unter gesperrten Ordnern gängige Einhängepunkte (z. B. /run/media/benutzer/Platte).</summary>
    private static readonly string[] UnixExceptions = ["/run/media", "/run/user", "/var/lib/media", "/var/media"];

    private static readonly Environment.SpecialFolder[] WindowsSystemFolders =
    [
        Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
        Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData
    ];

    /// <summary>Warum der Eintrag nicht als Freigabe taugt, oder <c>null</c>, wenn alles passt.</summary>
    /// <param name="others">Die übrigen Freigaben (ohne den geprüften Eintrag).</param>
    /// <param name="dataDirectory">Datenverzeichnis von MediaTaqqer.</param>
    public static string? GetProblem(FileRootSettings candidate, IEnumerable<FileRootSettings> others, string dataDirectory)
    {
        var name = candidate.Name.Trim();
        if (name.Length == 0) return "Bitte einen Namen angeben.";
        if (name.IndexOfAny(['/', '\\', ':']) >= 0) return "Der Name darf weder „/“, „\\“ noch „:“ enthalten.";

        if (string.IsNullOrWhiteSpace(candidate.Path) || candidate.Path.Contains('\0') ||
            !Path.IsPathFullyQualified(candidate.Path) || PathText.Segments(candidate.Path).Contains(".."))
        {
            return "Bitte einen vollständigen Pfad angeben, z. B. /media/serien oder D:\\Serien.";
        }

        var path = PathText.Normalize(candidate.Path);
        if (!Directory.Exists(path)) return "Der Ordner ist nicht vorhanden oder nicht erreichbar.";

        // Vor dem Auflösen prüfen: Unter Windows scheitert ResolveLinkTarget an einer Laufwerkswurzel
        if (IsDriveRoot(path)) return DriveRootProblem;

        // Eine Verknüpfung auf einen gesperrten Ordner darf die Sperre nicht umgehen
        string realPath;
        try
        {
            // Eine Netzfreigabe wie \\nas\serien ist selbst eine Pfadwurzel, dort gibt es nichts aufzulösen
            realPath = !IsPathRoot(path) && new DirectoryInfo(path).ResolveLinkTarget(returnFinalTarget: true)?.FullName is { } target
                ? PathText.Normalize(target)
                : path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Der Ordner konnte nicht geprüft werden: {ex.Message}";
        }

        if (IsDriveRoot(realPath)) return DriveRootProblem;

        if (IsSystemFolder(realPath)) return "Systemordner können keine Freigabe sein.";

        var data = PathText.Normalize(dataDirectory);
        if (PathText.IsEqualOrBelow(realPath, data) || PathText.IsEqualOrBelow(data, realPath))
        {
            return "Der Ordner enthält die Daten von MediaTaqqer oder liegt darin. Bitte einen anderen Ordner wählen.";
        }

        foreach (var other in others)
        {
            if (other.Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return $"Es gibt schon eine Freigabe mit dem Namen „{name}“.";
            }

            if (!Path.IsPathFullyQualified(other.Path)) continue;
            var otherPath = PathText.Normalize(other.Path);
            if (PathText.IsEqualOrBelow(path, otherPath) || PathText.IsEqualOrBelow(otherPath, path))
            {
                return $"Der Ordner überschneidet sich mit der Freigabe „{other.Name}“.";
            }
        }

        return null;
    }

    private const string DriveRootProblem = "Ein ganzes Laufwerk kann keine Freigabe sein. Bitte einen Unterordner wählen.";

    /// <summary>Laufwerk oder „/“, nicht aber eine Windows-Netzfreigabe: Die ist genau der Ordner, den jemand freigeben will.</summary>
    internal static bool IsDriveRoot(string path) => IsPathRoot(path) && !path.StartsWith(@"\\", StringComparison.Ordinal);

    private static bool IsPathRoot(string path) =>
        Path.GetPathRoot(path) is { Length: > 0 } root && Path.TrimEndingDirectorySeparator(root) == Path.TrimEndingDirectorySeparator(path);

    private static bool IsSystemFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsSystemFolders
                .Select(Environment.GetFolderPath)
                .Where(folder => folder.Length > 0)
                .Any(folder => PathText.IsEqualOrBelow(path, PathText.Normalize(folder)));
        }

        if (UnixExceptions.Any(folder => path != folder && PathText.IsEqualOrBelow(path, folder))) return false;
        return UnixContainerFolders.Contains(path) || UnixSystemFolders.Any(folder => PathText.IsEqualOrBelow(path, folder));
    }
}
