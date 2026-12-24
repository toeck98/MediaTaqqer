using System.Net;
using System.Text.Json;

namespace MediaTaqqer.Library.Online;

/// <summary>Eine TMDb-Anfrage ist gescheitert. <see cref="Exception.Message"/> ist für die Anzeige gedacht.</summary>
public sealed class TmdbException(string message, Exception? innerException = null) : Exception(message, innerException)
{
    /// <summary>Nur dieser eine Eintrag fehlt, TMDb selbst ist nutzbar.</summary>
    public bool IsNotFound { get; private init; }

    public static TmdbException From(HttpStatusCode status) => new(status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "TMDb lehnt den API-Key ab. Bitte den Key (v3) in den Einstellungen prüfen.",
        HttpStatusCode.TooManyRequests => "Das Anfragelimit von TMDb ist erreicht. Bitte kurz warten und erneut versuchen.",
        HttpStatusCode.NotFound => "TMDb kennt den angefragten Eintrag nicht.",
        >= HttpStatusCode.InternalServerError => "TMDb hat gerade eine Störung. Bitte später erneut versuchen.",
        _ => $"TMDb meldet einen Fehler (Code {(int)status})."
    }) { IsNotFound = status == HttpStatusCode.NotFound };

    /// <summary>Übersetzt technische Fehler in eine Meldung, mit der man etwas anfangen kann.</summary>
    public static TmdbException From(Exception exception) => new(exception switch
    {
        HttpRequestException => "TMDb ist nicht erreichbar. Bitte die Internetverbindung prüfen.",
        OperationCanceledException => "TMDb hat nicht rechtzeitig geantwortet.",
        JsonException => "TMDb hat unerwartet geantwortet. Möglicherweise blockiert ein Proxy oder Filter die Verbindung.",
        _ => $"TMDb meldet einen Fehler: {exception.Message}"
    }, exception);
}
