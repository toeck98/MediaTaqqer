using MediaTaqqer.Services;

namespace MediaTaqqer.Tests;

/// <summary>
/// Ersetzt echte CLI-Aufrufe (mkvmerge/mkvpropedit/exiftool) in Tests und protokolliert alle Aufrufe.
/// </summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    public List<(string FileName, IReadOnlyList<string> Arguments)> Calls { get; } = [];

    /// <summary>Das Abbruch-Token jedes Aufrufs.</summary>
    public List<CancellationToken> Tokens { get; } = [];

    /// <summary>Bestimmt das Ergebnis je Aufruf. Standard: Exitcode 0, keine Ausgabe.</summary>
    public Func<string, IReadOnlyList<string>, ProcessResult> Handler { get; set; } =
        (_, _) => new ProcessResult(0, string.Empty, string.Empty);

    public Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        var copy = arguments.ToList();
        Calls.Add((fileName, copy));
        Tokens.Add(ct);
        return Task.FromResult(Handler(fileName, copy));
    }
}

/// <summary>
/// Ersetzt <see cref="IHttpClientFactory"/> in Tests: liefert HttpClients, die nie ins Netz gehen,
/// sondern über <see cref="Responder"/> beantwortet werden, und merkt sich die angeforderten Client-Namen.
/// </summary>
public sealed class StubHttpClientFactory : IHttpClientFactory
{
    public List<string> RequestedNames { get; } = [];

    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } =
        _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(string.Empty) };

    public HttpClient CreateClient(string name)
    {
        RequestedNames.Add(name);
        return new HttpClient(new StubHandler(this), disposeHandler: true);
    }

    private sealed class StubHandler(StubHttpClientFactory owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(owner.Responder(request));
    }
}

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
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
