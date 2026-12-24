namespace MediaTaqqer.Library.MediaTools;

/// <summary>Sucht externe Programme: zuerst am eingestellten Ort, dann über die PATH-Variable (Linux, Docker).</summary>
public static class ToolLocator
{
    /// <summary>Das Programm im angegebenen Ordner, unter Windows wie unter Linux benannt, oder <c>null</c>.</summary>
    public static string? FindInFolder(string? folder, string toolName)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;

        return new[] { $"{toolName}.exe", toolName }
            .Select(name => Path.Combine(folder, name))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>Eine direkt angegebene Programmdatei; relative Pfade zählen auch ab dem Programmordner.</summary>
    public static string? FindFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) return path;

        var localPath = Path.Combine(AppContext.BaseDirectory, path);
        return File.Exists(localPath) ? localPath : null;
    }

    public static bool IsOnPath(string toolName, string? pathVariable = null) =>
        (pathVariable ?? Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(folder => FindInFolder(folder, toolName) != null);
}
