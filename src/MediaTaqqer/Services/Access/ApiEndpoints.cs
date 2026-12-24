using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Settings;
using Microsoft.AspNetCore.Mvc;

namespace MediaTaqqer.Services.Access;

/// <summary>Kleine Schnittstelle für andere Programme. Sie braucht statt der Anmeldung einen eigenen Schlüssel und ist ohne ihn aus.</summary>
public static class ApiEndpoints
{
    public const string InboxPath = "/api/inbox";
    private const int MaxBodyBytes = 64 * 1024;

    private sealed record InboxRequest(string? Path);

    public static void MapApiEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost(InboxPath, AnnounceAsync).AllowAnonymous().DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));

    /// <summary>32 zufällige Bytes, durch Ausprobieren nicht zu finden.</summary>
    public static string CreateKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static async Task<IResult> AnnounceAsync(HttpContext context, SettingsService settingsService, InboxWatcher watcher)
    {
        var key = (await settingsService.GetSettingsAsync()).ApiKey;
        if (string.IsNullOrWhiteSpace(key)) return Results.NotFound();
        if (!IsSame(GetKey(context.Request), key)) return Results.Json(new { error = "Der Schlüssel fehlt oder ist falsch." }, statusCode: StatusCodes.Status401Unauthorized);

        string? path;
        try
        {
            path = await ReadPathAsync(context.Request);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or BadHttpRequestException)
        {
            return Results.BadRequest(new { error = "Erwartet wird path als Formularfeld oder JSON." });
        }

        var entries = await watcher.AnnounceAsync(path);
        return entries.Count == 0
            ? Results.NotFound(new { error = "In keinem Eingangsordner gibt es dazu etwas." })
            : Results.Accepted(value: new { entries });
    }

    private static string GetKey(HttpRequest request)
    {
        const string bearer = "Bearer ";
        var authorization = request.Headers.Authorization.ToString();
        return authorization.StartsWith(bearer, StringComparison.OrdinalIgnoreCase) ? authorization[bearer.Length..].Trim() : request.Headers["X-Api-Key"].ToString();
    }

    private static async Task<string?> ReadPathAsync(HttpRequest request)
    {
        if (request.HasFormContentType) return (await request.ReadFormAsync(request.HttpContext.RequestAborted))["path"];
        if (request.ContentLength is null or 0) return null;
        return (await JsonSerializer.DeserializeAsync<InboxRequest>(request.Body, JsonSerializerOptions.Web, request.HttpContext.RequestAborted))?.Path;
    }

    /// <summary>Dauert immer gleich lang, damit die Antwortzeit nichts über den Schlüssel verrät.</summary>
    private static bool IsSame(string candidate, string key) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(candidate)), SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
