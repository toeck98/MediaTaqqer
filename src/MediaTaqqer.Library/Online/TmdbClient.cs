using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MediaTaqqer.Library.Online;

/// <summary>
/// Holt Daten von der TMDb-Schnittstelle (Version 3): wenige Anfragen gleichzeitig, kurzes Warten beim Anfragelimit und ein
/// Zwischenspeicher für Titeldaten.
/// </summary>
internal sealed class TmdbClient(IHttpClientFactory httpClientFactory, OnlineCache? cache)
{
    private const string BaseAddress = "https://api.themoviedb.org/3/";

    /// <summary>So viele Anfragen laufen höchstens gleichzeitig, auch wenn der Eingang hundert Dateien auf einmal prüft.</summary>
    private const int MaxParallelRequests = 4;
    private const int MaxRetries = 2;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new TmdbDateConverter() }
    };

    private readonly SemaphoreSlim _slots = new(MaxParallelRequests);

    /// <param name="useCache"><c>false</c>, wenn die Anfrage wirklich bei TMDb ankommen muss, etwa zum Prüfen des Keys.</param>
    /// <exception cref="TmdbException">Die Anfrage ist gescheitert, die Meldung ist für die Anzeige gedacht.</exception>
    public async Task<T> GetAsync<T>(string path, string apiKey, IReadOnlyList<(string Name, string? Value)> parameters, bool useCache, CancellationToken ct)
        where T : class
    {
        // Der API-Key gehört nicht auf die Platte und deshalb auch nicht in den Schlüssel
        var address = path + "?" + string.Join('&', parameters.Where(p => p.Value != null).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));
        var cacheKey = $"tmdb:{address}";

        await _slots.WaitAsync(ct);
        try
        {
            if (useCache && cache?.Get(cacheKey) is { } cached) return Parse<T>(cached);

            var body = await LoadAsync($"{BaseAddress}{address}&api_key={Uri.EscapeDataString(apiKey)}", ct);
            var result = Parse<T>(body);
            if (useCache) cache?.Set(cacheKey, body, CacheLifetime);
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            throw TmdbException.From(ex);
        }
        finally
        {
            _slots.Release();
        }
    }

    private async Task<string> LoadAsync(string address, CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient(TMDbService.HttpClientName);
        for (var attempt = 0; ; attempt++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(RequestTimeout);
            using var response = await client.GetAsync(address, timeout.Token);

            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < MaxRetries)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? DefaultWait;
                if (wait <= LongestWait)
                {
                    await Task.Delay(wait, ct);
                    continue;
                }
            }

            if (!response.IsSuccessStatusCode) throw TmdbException.From(response.StatusCode);
            return await response.Content.ReadAsStringAsync(timeout.Token);
        }
    }

    private static T Parse<T>(string body) where T : class =>
        JsonSerializer.Deserialize<T>(body, JsonOptions) ?? throw new JsonException("Leere Antwort");

    /// <summary>Unbekannte Daten liefert TMDb mal als <c>null</c>, mal als leeren Text.</summary>
    private sealed class TmdbDateConverter : JsonConverter<DateTime?>
    {
        public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            DateTime.TryParseExact(reader.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

        public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }
}
