using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace MediaTaqqer.Library.MediaTools;

/// <inheritdoc />
public class ProcessRunner : IProcessRunner
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan KillGracePeriod = TimeSpan.FromSeconds(5);

    private readonly ILogger<ProcessRunner> _logger;

    public ProcessRunner(ILogger<ProcessRunner>? logger = null)
    {
        _logger = logger ?? NullLogger<ProcessRunner>.Instance;
    }

    /// <summary>Welche Zeichenkodierung ein Programm annimmt: LC_ALL geht vor LC_CTYPE, das vor LANG.</summary>
    internal static bool UsesUtf8Locale(string? lcAll, string? lcCtype, string? lang)
    {
        var effective = new[] { lcAll, lcCtype, lang }.FirstOrDefault(value => !string.IsNullOrEmpty(value));
        return effective != null &&
               (effective.Contains("UTF-8", StringComparison.OrdinalIgnoreCase) ||
                effective.Contains("UTF8", StringComparison.OrdinalIgnoreCase));
    }

    public async Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        // ArgumentList statt Arguments-String: jedes Element ist exakt ein Argument,
        // Leerzeichen, Anführungszeichen und Sonderzeichen werden vom Framework korrekt behandelt.
        foreach (var argument in arguments)
        {
            psi.ArgumentList.Add(argument);
        }

        if (!OperatingSystem.IsWindows() && !UsesUtf8Locale(
                Environment.GetEnvironmentVariable("LC_ALL"),
                Environment.GetEnvironmentVariable("LC_CTYPE"),
                Environment.GetEnvironmentVariable("LANG")))
        {
            // In Containern und Systemdiensten fehlt die Sprachumgebung oft. MKVToolNix schneidet Dateinamen und
            // Spurnamen dann am ersten Umlaut ab, ohne einen Fehler zu melden.
            psi.Environment["LC_ALL"] = "C.UTF-8";
        }

        using var process = new Process { StartInfo = psi };

        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            _logger.LogError(ex, "Externes Tool konnte nicht gestartet werden: {Tool}", fileName);
            throw new ExternalToolException(
                fileName,
                $"Das Programm '{fileName}' konnte nicht gestartet werden. Bitte den Pfad in den Einstellungen prüfen. ({ex.Message})",
                ex);
        }

        // stdout und stderr sofort und nebenläufig leeren, damit ein voller Pipe-Puffer
        // den Prozess nie blockieren (Deadlock) kann.
        var stdOutTask = process.StandardOutput.ReadToEndAsync();
        var stdErrTask = process.StandardError.ReadToEndAsync();

        var effectiveTimeout = timeout ?? DefaultTimeout;
        using var timeoutCts = new CancellationTokenSource();
        if (effectiveTimeout != Timeout.InfiniteTimeSpan)
        {
            timeoutCts.CancelAfter(effectiveTimeout);
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException)
        {
            await KillProcessTreeAsync(process, fileName, stdOutTask, stdErrTask);

            if (ct.IsCancellationRequested)
            {
                throw;
            }

            throw new ExternalToolException(
                fileName,
                $"Zeitüberschreitung: '{Path.GetFileName(fileName)}' wurde nach {effectiveTimeout.TotalSeconds:F0} s abgebrochen.");
        }

        var stdOut = await stdOutTask;
        var stdErr = await stdErrTask;

        _logger.LogDebug("{Tool} beendet mit ExitCode {ExitCode}", fileName, process.ExitCode);
        return new ProcessResult(process.ExitCode, stdOut, stdErr);
    }

    private async Task KillProcessTreeAsync(Process process, string fileName, Task<string> stdOutTask, Task<string> stdErrTask)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // InvalidOperationException: Prozess ist bereits beendet - dann ist nichts mehr zu tun.
            _logger.LogDebug(ex, "Prozessbaum von {Tool} konnte nicht (mehr) beendet werden", fileName);
        }

        try
        {
            using var graceCts = new CancellationTokenSource(KillGracePeriod);
            await process.WaitForExitAsync(graceCts.Token);
            await Task.WhenAll(stdOutTask, stdErrTask).WaitAsync(KillGracePeriod);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or IOException or ObjectDisposedException)
        {
            // Die Lese-Tasks werden hier nur noch abgewartet, damit sie nicht unbeobachtet fehlschlagen.
            _logger.LogWarning(ex, "{Tool} reagierte nach dem Beenden des Prozessbaums nicht rechtzeitig", fileName);
        }
    }
}
