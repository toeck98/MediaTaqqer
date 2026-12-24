using System.Text;

namespace MediaTaqqer.Core.FileSystem;

/// <summary>
/// Schreibt Textdateien atomar: erst vollständig in '&lt;datei&gt;.tmp' (inkl. Flush auf den Datenträger),
/// dann ersetzt <see cref="File.Move(string, string, bool)"/> die Zieldatei. Bei einem Fehler oder Absturz
/// mitten im Schreiben bleibt die bisherige Datei intakt.
/// </summary>
public static class AtomicFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static async Task WriteAllTextAsync(string path, string content, CancellationToken ct = default)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = path + ".tmp";

        try
        {
            await using (var stream = new FileStream(
                             tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await stream.WriteAsync(Utf8NoBom.GetBytes(content), ct);
                await stream.FlushAsync(ct);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Die Temp-Datei ist nur ein Überbleibsel; der ursprüngliche Fehler wird ohnehin weitergereicht.
            System.Diagnostics.Debug.WriteLine($"Temporäre Datei '{path}' konnte nicht gelöscht werden: {ex.Message}");
        }
    }
}
