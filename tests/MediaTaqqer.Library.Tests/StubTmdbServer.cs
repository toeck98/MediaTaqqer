using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Ersatz für api.themoviedb.org: beantwortet alle Anfragen selbst, geht also nie ins Internet.</summary>
public sealed partial class StubTmdbServer
{
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public string Body { get; set; } = "{}";
    public bool IsUnreachable { get; set; }

    /// <summary>Eigene Antwort je Adresse, z. B. „/3/tv/1?language=de-DE“ (ohne API-Key). Ohne Treffer gilt <see cref="Body"/>, leer heißt 404.</summary>
    public Func<string, string?>? BodyFor { get; set; }

    /// <summary>Alle Anfragen in der Reihenfolge ihres Eingangs, ohne API-Key.</summary>
    public ConcurrentQueue<string> Requests { get; } = [];

    public TMDbService CreateService(SettingsService settings, OnlineCache? cache = null) =>
        new(settings, new StubHttpClientFactory { Responder = Answer }, cache);

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        if (IsUnreachable) throw new HttpRequestException("Keine Verbindung");

        var address = ApiKey().Replace(request.RequestUri!.PathAndQuery, string.Empty);
        Requests.Enqueue(address);
        var body = BodyFor?.Invoke(address) ?? Body;
        var response = new HttpResponseMessage(body.Length == 0 ? HttpStatusCode.NotFound : Status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        if (Status == HttpStatusCode.TooManyRequests) response.Headers.RetryAfter = new(TimeSpan.FromMilliseconds(1));
        return response;
    }

    [GeneratedRegex("&?api_key=[^&]*")]
    private static partial Regex ApiKey();
}
