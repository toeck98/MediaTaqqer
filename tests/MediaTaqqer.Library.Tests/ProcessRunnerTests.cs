using System.Diagnostics;
using MediaTaqqer.Library.MediaTools;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>
/// Tests mit echten Prozessen. Sie nutzen die Standard-Shell des Betriebssystems (sh bzw. cmd),
/// da dafür keine zusätzlichen Tools installiert sein müssen.
/// </summary>
public class ProcessRunnerTests
{
    private readonly ProcessRunner _runner = new();

    private static bool IsWindows => OperatingSystem.IsWindows();

    [Fact]
    public async Task RunAsync_CapturesStdOutStdErrAndExitCode()
    {
        var (file, args) = IsWindows
            ? ("cmd", new[] { "/c", "echo hello& echo problem 1>&2& exit /b 3" })
            : ("sh", new[] { "-c", "echo hello; echo problem 1>&2; exit 3" });

        var result = await _runner.RunAsync(file, args);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("hello", result.StdOut);
        Assert.Contains("problem", result.StdErr);
        Assert.Contains("problem", result.ErrorText);
    }

    [Fact]
    public async Task RunAsync_ErrorText_FallsBackToStdOutWhenStdErrIsEmpty()
    {
        var (file, args) = IsWindows
            ? ("cmd", new[] { "/c", "echo Error: nur stdout& exit /b 2" })
            : ("sh", new[] { "-c", "echo 'Error: nur stdout'; exit 2" });

        var result = await _runner.RunAsync(file, args);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal("Error: nur stdout", result.ErrorText);
    }

    [Fact]
    public async Task RunAsync_PassesEachArgumentUnchanged_EvenWithSpacesAndQuotes()
    {
        if (IsWindows) return; // sh-spezifischer Test ($1-Zugriff); Windows-Quoting wird von ArgumentList übernommen

        const string tricky = "Director's \"Cut\" --edit $HOME `x` ; rm -rf /";

        var result = await _runner.RunAsync("sh", ["-c", "printf '%s' \"$1\"", "ignored-name", tricky]);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(tricky, result.StdOut);
    }

    [Fact]
    public async Task RunAsync_LargeOutputOnBothStreams_DoesNotDeadlock()
    {
        if (IsWindows) return;

        // ~2 MB auf stdout UND stderr: ein ungelesener Pipe-Puffer (~64 KB) würde den Prozess blockieren
        const string script = "head -c 1000000 /dev/zero | tr '\\0' 'a'; head -c 1000000 /dev/zero | tr '\\0' 'b' 1>&2";

        var run = _runner.RunAsync("sh", ["-c", script], TimeSpan.FromSeconds(60));
        var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30)));

        Assert.Same(run, finished);
        var result = await run;
        Assert.Equal(1_000_000, result.StdOut.Length);
        Assert.Equal(1_000_000, result.StdErr.Length);
    }

    [Fact]
    public async Task RunAsync_Cancellation_KillsWholeProcessTreeAndThrows()
    {
        if (IsWindows) return;

        // sh startet 'sleep' als Kindprozess: nur der Kill des gesamten Baums gibt die Pipes wieder frei
        using var cts = new CancellationTokenSource();
        var stopwatch = Stopwatch.StartNew();

        var run = _runner.RunAsync("sh", ["-c", "sleep 60; echo never"], ct: cts.Token);
        await Task.Delay(300);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), $"Abbruch dauerte {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task RunAsync_AlreadyCancelledToken_ThrowsWithoutStartingProcess()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _runner.RunAsync("this-tool-does-not-exist", [], ct: cts.Token));
    }

    [Fact]
    public async Task RunAsync_Timeout_KillsProcessAndThrowsExternalToolException()
    {
        if (IsWindows) return;

        var ex = await Assert.ThrowsAsync<ExternalToolException>(
            () => _runner.RunAsync("sh", ["-c", "sleep 60"], TimeSpan.FromMilliseconds(500)));

        Assert.Contains("Zeitüberschreitung", ex.Message);
    }

    [Fact]
    public async Task RunAsync_ToolNotFound_ThrowsExternalToolExceptionWithToolPath()
    {
        const string missing = "mediataqqer-this-tool-does-not-exist";

        var ex = await Assert.ThrowsAsync<ExternalToolException>(() => _runner.RunAsync(missing, ["--version"]));

        Assert.Equal(missing, ex.ToolPath);
        Assert.Contains(missing, ex.Message);
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(null, null, "", false)]
    [InlineData(null, null, "C", false)]
    [InlineData(null, null, "de_DE.UTF-8", true)]
    [InlineData(null, null, "en_US.utf8", true)]
    [InlineData("C", null, "de_DE.UTF-8", false)] // LC_ALL geht vor
    [InlineData("", "C.UTF-8", "C", true)]
    public void UsesUtf8Locale_FollowsPosixOrder(string? lcAll, string? lcCtype, string? lang, bool expected) =>
        Assert.Equal(expected, ProcessRunner.UsesUtf8Locale(lcAll, lcCtype, lang));
}
