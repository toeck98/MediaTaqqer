using System.Net;

namespace MediaTaqqer.Library.Jellyfin;

/// <summary>Eine Anfrage an Jellyfin ist gescheitert. <see cref="Exception.Message"/> ist für die Anzeige gedacht.</summary>
public sealed class JellyfinException(string message, Exception? innerException = null) : Exception(message, innerException)
{
    public static JellyfinException From(HttpResponseMessage response) => new(response.StatusCode switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Jellyfin lehnt den API-Schlüssel ab.",
        HttpStatusCode.NotFound => "Unter dieser Adresse antwortet kein Jellyfin.",
        >= HttpStatusCode.MultipleChoices and < HttpStatusCode.BadRequest =>
            $"Der Server leitet auf {response.Headers.Location?.GetLeftPart(UriPartial.Path) ?? "eine andere Adresse"} um. Bitte die endgültige Adresse eintragen.",
        HttpStatusCode.ServiceUnavailable => "Jellyfin startet gerade oder ist nicht bereit.",
        _ => $"Jellyfin meldet einen Fehler (Code {(int)response.StatusCode})."
    });
}
