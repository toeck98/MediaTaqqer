using System.Net.Http;
using System.Text.Json;
using TMDbLib.Objects.Exceptions;

namespace MediaTaqqer.Library.Online;

/// <summary>Eine TMDb-Anfrage ist gescheitert. <see cref="Exception.Message"/> ist für die Anzeige gedacht.</summary>
public sealed class TmdbException(string message, Exception? innerException = null) : Exception(message, innerException)
{
    /// <summary>Übersetzt Fehler von TMDbLib und HttpClient in eine Meldung, mit der man etwas anfangen kann.</summary>
    public static TmdbException From(Exception exception) => new(Describe(exception), exception);

    private static string Describe(Exception exception) => exception switch
    {
        TMDbAuthenticationException => "TMDb lehnt den API-Key ab. Bitte den Key (v3) in den Einstellungen prüfen.",
        RequestLimitExceededException => "Das Anfragelimit von TMDb ist erreicht. Bitte kurz warten und erneut versuchen.",
        TMDbServerException or TMDbServiceUnavailableException => "TMDb hat gerade eine Störung. Bitte später erneut versuchen.",
        HttpRequestException => "TMDb ist nicht erreichbar. Bitte die Internetverbindung prüfen.",
        OperationCanceledException or TimeoutException => "TMDb hat nicht rechtzeitig geantwortet.",
        JsonException => "TMDb hat unerwartet geantwortet. Möglicherweise blockiert ein Proxy oder Filter die Verbindung.",
        _ => $"TMDb meldet einen Fehler: {exception.Message}"
    };
}
