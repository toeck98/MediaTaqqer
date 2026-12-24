using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MediaTaqqer.Library.Jellyfin;

/// <summary>Spricht mit der Schnittstelle von Jellyfin. Geprüft gegen Version 12.4.</summary>
public sealed class JellyfinClient(IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "Jellyfin";

    private static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Alle Folgen einer großen Bibliothek auf einmal brauchen länger.</summary>
    private static readonly TimeSpan LongTimeout = TimeSpan.FromMinutes(3);

    /// <summary>So viele Einträge passen in eine Adresse.</summary>
    private const int MaxIdsPerRequest = 50;
    private const int MaxPathsPerRequest = 200;

    /// <summary>Prüft Adresse und Schlüssel.</summary>
    public async Task<JellyfinServerInfo> GetInfoAsync(JellyfinSettings settings, CancellationToken ct = default) =>
        await GetAsync<JellyfinServerInfo>(settings, "System/Info", ShortTimeout, ct);

    public async Task<IReadOnlyList<JellyfinFolder>> GetFoldersAsync(JellyfinSettings settings, CancellationToken ct = default) =>
        (await GetAsync<List<FolderResponse>>(settings, "Library/VirtualFolders", ShortTimeout, ct))
        .Select(f => new JellyfinFolder(f.Name ?? string.Empty, f.CollectionType, f.Locations ?? []))
        .ToList();

    /// <summary>Alle Filme, Serien und Folgen, die als Datei vorliegen.</summary>
    public async Task<IReadOnlyList<JellyfinItem>> GetItemsAsync(JellyfinSettings settings, CancellationToken ct = default)
    {
        var items = (await GetAsync<ItemsResponse>(
            settings, "Items?Recursive=true&IncludeItemTypes=Movie,Series,Episode&Fields=Path,ProviderIds,MediaSourceCount&EnableImages=false&EnableUserData=false", LongTimeout, ct)).Items ?? [];

        // Die Liste nennt nur die erste Fassung. Die Quellen aller Einträge mitzuladen wäre bei großen Bibliotheken viel zu viel
        var versions = new Dictionary<string, List<string>>();
        foreach (var ids in items.Where(i => i.MediaSourceCount > 1).Select(i => i.Id).Chunk(MaxIdsPerRequest))
        {
            var details = await GetAsync<ItemsResponse>(settings, $"Items?Ids={string.Join(',', ids)}&Fields=MediaSources&EnableImages=false&EnableUserData=false", LongTimeout, ct);
            foreach (var item in details.Items ?? []) versions[item.Id] = item.MediaSources?.Select(s => s.Path).OfType<string>().ToList() ?? [];
        }

        return items
            .Where(i => i.Path != null && Enum.TryParse<JellyfinItemType>(i.Type, out _))
            .Select(i => new JellyfinItem
            {
                Id = i.Id,
                Type = Enum.Parse<JellyfinItemType>(i.Type!),
                Name = i.Name ?? string.Empty,
                TmdbId = i.ProviderIds?.FirstOrDefault(p => p.Key.Equals("Tmdb", StringComparison.OrdinalIgnoreCase)).Value is { } tmdb
                         && int.TryParse(tmdb, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null,
                SeriesId = i.SeriesId,
                SeriesName = i.SeriesName,
                Season = i.ParentIndexNumber,
                Episode = i.IndexNumber,
                LastEpisode = i.IndexNumberEnd,
                Paths = versions.GetValueOrDefault(i.Id, []).Prepend(i.Path!).Distinct().ToList()
            })
            .ToList();
    }

    /// <summary>Nennt Jellyfin geänderte Pfade. Es liest sie nach kurzer Wartezeit neu ein, unbekannte übergeht es.</summary>
    /// <param name="paths">Aus Sicht von Jellyfin.</param>
    public async Task ReportChangesAsync(JellyfinSettings settings, IEnumerable<(string Path, bool Exists)> paths, CancellationToken ct = default)
    {
        foreach (var chunk in paths.Chunk(MaxPathsPerRequest))
        {
            var body = new { Updates = chunk.Select(p => new { p.Path, UpdateType = p.Exists ? "Created" : "Deleted" }) };
            using var response = await SendAsync(settings, HttpMethod.Post, "Library/Media/Updated", JsonContent.Create(body, options: JsonSerializerOptions.Default), ShortTimeout, ct);
        }
    }

    /// <summary>Seite eines Eintrags in der Weboberfläche von Jellyfin.</summary>
    public static string GetWebAddress(JellyfinSettings settings, string itemId) => $"{settings.Url.Trim().TrimEnd('/')}/web/#/details?id={itemId}";

    private async Task<T> GetAsync<T>(JellyfinSettings settings, string path, TimeSpan timeout, CancellationToken ct) where T : class
    {
        using var response = await SendAsync(settings, HttpMethod.Get, path, null, timeout, ct);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonSerializerOptions.Web, ct) ?? throw new JsonException("Leere Antwort");
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or IOException)
        {
            throw new JellyfinException("Der Server antwortet nicht wie Jellyfin. Stimmt die Adresse?", ex);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(JellyfinSettings settings, HttpMethod method, string path, HttpContent? content, TimeSpan timeout, CancellationToken ct)
    {
        if (settings.GetProblem() is { } problem) throw new JellyfinException(problem);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        using var request = new HttpRequestMessage(method, $"{settings.Url.Trim().TrimEnd('/')}/{path}") { Content = content };

        // Den älteren Kopf „X-Emby-Token“ nimmt Jellyfin 12 nicht mehr an
        request.Headers.Authorization = new AuthenticationHeaderValue("MediaBrowser", $"Token=\"{Uri.EscapeDataString(settings.ApiKey.Trim())}\"");
        try
        {
            var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, limit.Token);
            if (response.IsSuccessStatusCode) return response;
            using (response) throw JellyfinException.From(response);
        }
        catch (HttpRequestException ex)
        {
            throw new JellyfinException("Jellyfin ist nicht erreichbar.", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new JellyfinException("Jellyfin hat nicht rechtzeitig geantwortet.", ex);
        }
    }

    private sealed record FolderResponse(string? Name, string? CollectionType, List<string>? Locations);

    private sealed record ItemsResponse(List<ItemResponse>? Items);

    private sealed record ItemResponse(
        string Id, string? Type, string? Name, string? Path, Dictionary<string, string?>? ProviderIds, string? SeriesId, string? SeriesName,
        int? ParentIndexNumber, int? IndexNumber, int? IndexNumberEnd, int? MediaSourceCount, List<SourceResponse>? MediaSources);

    private sealed record SourceResponse(string? Path);
}
