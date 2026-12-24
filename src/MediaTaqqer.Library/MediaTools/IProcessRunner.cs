namespace MediaTaqqer.Library.MediaTools;

/// <summary>Ergebnis eines beendeten externen Prozesses.</summary>
public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr)
{
    /// <summary>Bevorzugt stderr, fällt auf stdout zurück (mkvmerge/mkvpropedit melden Fehler oft über stdout).</summary>
    public string ErrorText => string.IsNullOrWhiteSpace(StdErr) ? StdOut.Trim() : StdErr.Trim();
}

/// <summary>
/// Wird geworfen, wenn ein externes Tool nicht gestartet werden kann oder die Zeitüberschreitung erreicht wurde.
/// Abbruch durch den Benutzer führt dagegen zu einer <see cref="OperationCanceledException"/>.
/// </summary>
public class ExternalToolException : Exception
{
    public string ToolPath { get; }

    public ExternalToolException(string toolPath, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ToolPath = toolPath;
    }
}

/// <summary>
/// Führt externe CLI-Programme (mkvmerge, mkvpropedit, exiftool) sicher aus.
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// Startet <paramref name="fileName"/> mit den übergebenen Argumenten (kein Shell-Escaping nötig),
    /// liest stdout/stderr nebenläufig (UTF-8) und wartet auf das Prozessende.
    /// </summary>
    /// <param name="fileName">Pfad oder Name der ausführbaren Datei.</param>
    /// <param name="arguments">Einzelne Argumente; jedes Element wird als genau ein Argument übergeben.</param>
    /// <param name="timeout">Maximale Laufzeit. <c>null</c> = Standard (10 Minuten), <see cref="Timeout.InfiniteTimeSpan"/> = unbegrenzt.</param>
    /// <param name="ct">Bei Abbruch wird der gesamte Prozessbaum beendet.</param>
    /// <exception cref="ExternalToolException">Prozess nicht startbar oder Zeitüberschreitung.</exception>
    /// <exception cref="OperationCanceledException">Abbruch über <paramref name="ct"/>.</exception>
    Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken ct = default);
}
