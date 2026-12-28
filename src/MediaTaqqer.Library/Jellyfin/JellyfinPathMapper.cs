using System.Text;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Library.Jellyfin;

/// <summary>Übersetzt Pfade der Bibliothek in die Sicht von Jellyfin, das oft in einem anderen Container oder auf einem anderen Rechner läuft.</summary>
public sealed class JellyfinPathMapper
{
    private readonly List<(string Local, string Remote)> _folders;

    public JellyfinPathMapper(JellyfinSettings settings, CategorySet categories)
    {
        _folders = categories.GetFolders()
            .Select(f => f.Path)
            .Distinct()
            .Select(p => (Local: PathText.Normalize(p), Remote: TrimEnd(settings.GetRemotePath(p) ?? p)))
            .OrderByDescending(f => f.Local.Length) // der tiefste passende Ordner gewinnt
            .ToList();
    }

    /// <summary>Ordner der Bibliothek auf beiden Seiten.</summary>
    public IReadOnlyList<(string Local, string Remote)> Folders => _folders;

    /// <summary><c>null</c>, wenn der Pfad nicht zur Bibliothek gehört oder Jellyfin nichts angeht, z. B. im Papierkorb.</summary>
    public string? ToRemote(string localPath)
    {
        var path = PathText.Normalize(localPath);
        var folder = _folders.Find(f => PathText.IsEqualOrBelow(path, f.Local));
        if (folder.Local == null) return null;

        var segments = PathText.Segments(path[folder.Local.Length..]);
        return segments.Contains(RecycleBin.FolderName) ? null : Join(folder.Remote, segments);
    }

    /// <summary><c>null</c>, wenn der Pfad in keinem Ordner der Bibliothek liegt.</summary>
    public string? ToLocal(string remotePath)
    {
        var folder = _folders.Find(f => IsEqualOrBelow(remotePath, f.Remote));
        return folder.Local == null ? null : Path.Combine([folder.Local, .. Split(remotePath).Skip(Split(folder.Remote).Length)]);
    }

    private static string[] Split(string remotePath) => remotePath.Split(IsWindows(remotePath) ? ['/', '\\'] : ['/'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Zum Vergleichen: Windows unterscheidet keine Großschreibung, und Umlaute gibt es in zwei Schreibweisen.</summary>
    public static string GetKey(string remotePath)
    {
        var path = TrimEnd(remotePath).Normalize(NormalizationForm.FormC);
        return IsWindows(path) ? path.Replace('/', '\\').ToUpperInvariant() : path;
    }

    public static bool IsEqualOrBelow(string remotePath, string remoteParent)
    {
        var (path, parent) = (GetKey(remotePath), GetKey(remoteParent));
        return path.StartsWith(parent, StringComparison.Ordinal) && (path.Length == parent.Length || parent[^1] is '/' or '\\' || path[parent.Length] is '/' or '\\');
    }

    /// <summary>Welcher Ordner in Jellyfin vermutlich gemeint ist. <c>null</c>, wenn das nicht eindeutig ist.</summary>
    public static string? Propose(LibraryFolder library,IReadOnlyList<JellyfinFolder> folders)
    {
        var locations = folders.SelectMany(f => f.Locations).ToList();
        if (locations.Find(l => GetKey(l) == GetKey(library.Path)) is { } same) return same;

        var type = library.Category.Kind == MediaKind.Movie ? "movies" : "tvshows";
        var candidates = folders.Where(f => f.CollectionType is null || f.CollectionType.Equals(type, StringComparison.OrdinalIgnoreCase)).SelectMany(f => f.Locations).ToList();
        var name = PathText.Segments(library.Path).LastOrDefault();
        var sameName = candidates.Where(l => TrimEnd(l).Split('/', '\\')[^1].Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return sameName.Count == 1 ? sameName[0] : sameName.Count == 0 && candidates.Count == 1 ? candidates[0] : null;
    }

    private static string Join(string remote, string[] segments)
    {
        if (segments.Length == 0) return remote;
        var separator = IsWindows(remote) ? '\\' : '/';
        return $"{remote.TrimEnd('/', '\\')}{separator}{string.Join(separator, segments)}";
    }

    /// <summary>„D:\Filme“ oder „\\server\filme“.</summary>
    private static bool IsWindows(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) || path is [_, ':', ..];

    private static string TrimEnd(string path)
    {
        var trimmed = path.Trim();
        var result = IsWindows(trimmed) ? trimmed.TrimEnd('/', '\\') : trimmed.TrimEnd('/');
        return result.Length == 0 ? "/" : result;
    }
}
