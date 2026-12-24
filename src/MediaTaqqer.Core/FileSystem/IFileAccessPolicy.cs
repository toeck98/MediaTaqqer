namespace MediaTaqqer.Core.FileSystem;

public enum FileAccessKind
{
    /// <summary>Auflisten und lesen.</summary>
    Read,

    /// <summary>Anlegen, ändern, umbenennen, verschieben oder löschen.</summary>
    Write
}

/// <summary>Der Zugriff auf einen Pfad ist nicht erlaubt. <see cref="Exception.Message"/> ist für die Anzeige gedacht.</summary>
public sealed class FileAccessDeniedException(string message) : UnauthorizedAccessException(message);

/// <summary>Legt fest, auf welche Ordner MediaTaqqer zugreifen darf. Ohne Freigabe gibt es keinen Dateizugriff.</summary>
public interface IFileAccessPolicy
{
    IReadOnlyList<FileRoot> Roots { get; }

    /// <summary>Warum der Zugriff nicht erlaubt ist, oder <c>null</c>, wenn er erlaubt ist.</summary>
    string? GetDenialReason(string path, FileAccessKind kind);

    /// <summary>Pfad für die Oberfläche: „Freigabe:/relativer/Pfad“. Serverpfade außerhalb der Freigaben werden nicht verraten.</summary>
    string ToDisplayPath(string path);

    /// <summary>Umkehrung von <see cref="ToDisplayPath"/>; <c>null</c>, wenn der Text keine Freigabe nennt.</summary>
    string? FromDisplayPath(string displayPath);
}

public static class FileAccessPolicyExtensions
{
    /// <exception cref="FileAccessDeniedException">Der Zugriff ist nicht erlaubt.</exception>
    public static void EnsureAllowed(this IFileAccessPolicy policy, string path, FileAccessKind kind)
    {
        if (policy.GetDenialReason(path, kind) is { } reason)
        {
            throw new FileAccessDeniedException($"{policy.ToDisplayPath(path)}: {reason}");
        }
    }

    /// <summary>Ist das ein vorhandener Ordner, der gelesen werden darf?</summary>
    public static bool IsAccessibleFolder(this IFileAccessPolicy policy, string? path) =>
        !string.IsNullOrWhiteSpace(path) && policy.GetDenialReason(path, FileAccessKind.Read) == null && Directory.Exists(path);
}
