namespace MediaTaqqer.Core.FileSystem;

/// <summary>
/// Erlaubt Zugriffe nur innerhalb der Freigaben, auch dann, wenn unterwegs Verknüpfungen (Symlinks) liegen: Jede wird
/// aufgelöst und muss wieder in einer Freigabe landen. Aufbau nach dem Vorbild von ComicBäqqer (FileAccessPolicy).
/// </summary>
public sealed class FileAccessPolicy : IFileAccessPolicy
{
    private const int MaxLinkDepth = 8;

    private volatile IReadOnlyList<FileRoot> _roots = [];

    public IReadOnlyList<FileRoot> Roots => _roots;

    /// <summary>Ersetzt alle Freigaben. Einträge ohne Namen oder ohne vollständigen Pfad werden ausgelassen.</summary>
    public void SetRoots(IEnumerable<FileRootSettings> roots)
    {
        _roots = roots
            .Where(r => !string.IsNullOrWhiteSpace(r.Name) && !string.IsNullOrWhiteSpace(r.Path) && Path.IsPathFullyQualified(r.Path))
            .Select(r => new FileRoot(r.Name.Trim(), PathText.Normalize(r.Path), r.ReadOnly))
            .DistinctBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public string? GetDenialReason(string path, FileAccessKind kind)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0') || !Path.IsPathFullyQualified(path))
        {
            return "Kein gültiger Pfad";
        }

        try
        {
            return PathText.Segments(path).Contains("..")
                ? "„..“ ist nicht erlaubt"
                : Check(PathText.Normalize(path), kind, depth: 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Der Pfad konnte nicht geprüft werden: {ex.Message}";
        }
    }

    private string? Check(string fullPath, FileAccessKind kind, int depth)
    {
        if (depth > MaxLinkDepth) return "Zu viele verschachtelte Verknüpfungen";

        var root = FindRoot(fullPath);
        if (root == null)
        {
            return depth == 0 ? "Liegt außerhalb der Freigaben" : "Die Verknüpfung zeigt aus den Freigaben heraus";
        }

        if (kind == FileAccessKind.Write)
        {
            if (root.ReadOnly) return $"Die Freigabe „{root.Name}“ ist schreibgeschützt";
            if (fullPath.Length == root.FullPath.Length) return "Der Ordner der Freigabe selbst darf nicht verändert werden";
        }

        var current = root.FullPath;
        foreach (var segment in PathText.Segments(fullPath[root.FullPath.Length..]))
        {
            current = Path.Combine(current, segment);
            var entry = new FileInfo(current);
            if (entry.LinkTarget == null) continue;

            var target = entry.ResolveLinkTarget(returnFinalTarget: true);
            if (target == null) return "Das Ziel der Verknüpfung ist unbekannt";

            // Das Ziel selbst darf der Ordner einer Freigabe sein, dort hinein zu schreiben ist ja erlaubt
            var targetPath = PathText.Normalize(target.FullName);
            var targetRoot = FindRoot(targetPath);
            var targetKind = targetRoot is { ReadOnly: false } && targetRoot.FullPath.Length == targetPath.Length
                ? FileAccessKind.Read
                : kind;
            if (Check(targetPath, targetKind, depth + 1) is { } reason) return reason;
        }

        return null;
    }

    private FileRoot? FindRoot(string fullPath) =>
        _roots.Where(r => PathText.IsEqualOrBelow(fullPath, r.FullPath)).MaxBy(r => r.FullPath.Length);

    public string ToDisplayPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        if (!Path.IsPathFullyQualified(path)) return path;

        var fullPath = PathText.Normalize(path);
        var root = FindRoot(fullPath);
        return root == null
            ? $"(außerhalb der Freigaben) {Path.GetFileName(fullPath)}"
            : $"{root.Name}:/{string.Join('/', PathText.Segments(fullPath[root.FullPath.Length..]))}";
    }

    public string? FromDisplayPath(string displayPath)
    {
        var separator = displayPath.IndexOf(":/", StringComparison.Ordinal);
        if (separator <= 0) return null;

        var root = _roots.FirstOrDefault(r => r.Name.Equals(displayPath[..separator].Trim(), StringComparison.OrdinalIgnoreCase));
        return root == null
            ? null
            : Path.Combine([root.FullPath, .. PathText.Segments(displayPath[(separator + 2)..])]);
    }
}
