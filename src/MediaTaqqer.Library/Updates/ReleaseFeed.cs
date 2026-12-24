using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MediaTaqqer.Library.Updates;

/// <summary>Liest die veröffentlichten Versionen bei GitHub. Übertragen wird nichts außer der Anfrage selbst.</summary>
public sealed class ReleaseFeed(IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "Releases";

    private const string Address = "https://api.github.com/repos/toeck98/MediaTaqqer/releases?per_page=30";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private sealed record AssetResponse(string? Name, [property: JsonPropertyName("browser_download_url")] string? Url, long Size);

    private sealed record ReleaseResponse(
        [property: JsonPropertyName("tag_name")] string? Tag, string? Body, bool Draft, bool Prerelease,
        [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt, List<AssetResponse>? Assets);

    /// <summary>Fertige Versionen, neueste zuerst.</summary>
    /// <exception cref="UpdateException"/>
    public async Task<IReadOnlyList<AppRelease>> GetReleasesAsync(CancellationToken ct = default) =>
        (await GetAsync<List<ReleaseResponse>>(Address, ct))
        .Where(r => r is { Draft: false, Prerelease: false })
        .Select(r => ParseVersion(r.Tag) is { } version
            ? new AppRelease(version, r.Body ?? string.Empty, r.PublishedAt ?? default,
                (r.Assets ?? []).Where(a => a is { Name: not null, Url: not null }).Select(a => new ReleaseAsset(a.Name!, a.Url!, a.Size)).ToList())
            : null)
        .OfType<AppRelease>()
        .OrderByDescending(r => r.Version)
        .ToList();

    /// <exception cref="UpdateException"/>
    public Task<ReleaseManifest> GetManifestAsync(AppRelease release, CancellationToken ct = default) =>
        release.Assets.FirstOrDefault(a => a.Name == ReleaseInstaller.ManifestFile) is { } asset
            ? GetAsync<ReleaseManifest>(asset.Url, ct)
            : throw new UpdateException($"Version {release.VersionText} hat keine Prüfsummen und lässt sich nicht von hier aus einrichten.");

    /// <summary>Drei Zahlen mit oder ohne „v“, sonst <c>null</c>.</summary>
    public static Version? ParseVersion(string? text) =>
        Version.TryParse(text?.TrimStart('v'), out var version) && version is { Build: >= 0, Revision: < 0 } ? version : null;

    private async Task<T> GetAsync<T>(string address, CancellationToken ct) where T : class
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            using var response = await SendAsync(httpClientFactory, address, limit.Token);
            await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonSerializerOptions.Web, limit.Token) ?? throw new JsonException("Leere Antwort");
        }
        catch (JsonException ex)
        {
            throw new UpdateException("Die Antwort von GitHub ist nicht lesbar.", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new UpdateException("GitHub ist nicht erreichbar.", ex);
        }
    }

    /// <summary>Holt eine Adresse, aber nur verschlüsselt und nur von GitHub.</summary>
    internal static async Task<HttpResponseMessage> SendAsync(IHttpClientFactory httpClientFactory, string address, CancellationToken ct)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host is not ("api.github.com" or "github.com"))
        {
            throw new UpdateException("Die Adresse führt nicht zu GitHub.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("UpdateCheck/1.0"); // GitHub verlangt eine Angabe
        var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            throw new UpdateException(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests
                ? "GitHub nimmt gerade keine weiteren Anfragen an. Bitte später noch einmal versuchen."
                : $"GitHub meldet Fehler {(int)response.StatusCode}.");
        }
    }
}
