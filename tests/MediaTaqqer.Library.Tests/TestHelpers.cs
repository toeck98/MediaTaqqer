using MediaTaqqer.Library.MediaTools;

namespace MediaTaqqer.Library.Tests;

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
