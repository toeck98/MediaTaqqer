namespace MediaTaqqer.Tests.Shared;

/// <summary>Legt ein eindeutiges temporäres Verzeichnis an und löscht es beim Dispose.</summary>
public sealed class TempDirectory : IDisposable
{
    public string Path { get; }

    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MediaTaqqer_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    /// <summary>Erzeugt eine Datei (inkl. fehlender Unterordner) und liefert den vollen Pfad.</summary>
    public string CreateFile(string relativePath, string content = "x")
    {
        var fullPath = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        return fullPath;
    }

    public string Combine(params string[] parts) =>
        System.IO.Path.Combine(new[] { Path }.Concat(parts).ToArray());

    public void Dispose()
    {
        // Unter Windows hält der Virenscanner frische Dateien kurz fest. Eine wirklich offen gelassene Datei fällt weiter auf.
        for (var attempt = 1; Directory.Exists(Path); attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(100);
            }
        }
    }
}
