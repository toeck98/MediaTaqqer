using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Webhooks;

/// <summary>Ein Ereignis, das MediaTaqqer nach außen meldet.</summary>
/// <param name="Event">Fester englischer Name, nach dem der Empfänger unterscheidet, z. B. „job_finished“.</param>
/// <param name="State">„success“, „warning“, „error“ oder „cancelled“.</param>
/// <param name="Title">Kurze Überschrift für eine Benachrichtigung.</param>
/// <param name="Message">Ein Satz dazu.</param>
/// <param name="Errors">Einzelne Fehler, höchstens die ersten zwanzig.</param>
public sealed record WebhookEvent(string Event, string State, string Title, string Message, IReadOnlyList<string>? Errors = null)
{
    public DateTimeOffset Time { get; init; } = DateTimeOffset.Now;
    public string App => "MediaTaqqer";
}

/// <summary>Das Ereignis ist nicht angekommen. <see cref="Exception.Message"/> ist für die Anzeige gedacht und nennt nie die Adresse.</summary>
public sealed class WebhookException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Schickt Ereignisse als JSON per POST an eine frei wählbare Adresse, zum Beispiel an einen Webhook-Auslöser in Home
/// Assistant. Die Adresse ist dort zugleich das Geheimnis und gehört deshalb in kein Protokoll.
/// </summary>
public sealed class WebhookSender(IHttpClientFactory httpClientFactory, SettingsService settings, TimeProvider? clock = null, ILogger<WebhookSender>? logger = null)
{
    public const string HttpClientName = "Webhook";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)];

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger<WebhookSender>.Instance;

    /// <summary>Begrenzt, damit ein lange fehlender Empfänger nicht den Speicher füllt. Alte Ereignisse interessieren dann nicht mehr.</summary>
    private readonly Channel<WebhookEvent> _queue = Channel.CreateBounded<WebhookEvent>(new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest });

    /// <summary>Was an der Adresse nicht stimmt, oder <c>null</c>. Leer ist in Ordnung.</summary>
    public static string? GetProblem(string url) =>
        string.IsNullOrWhiteSpace(url) || JellyfinSettings.IsWebAddress(url) ? null : "Die Adresse des Webhooks muss mit http:// oder https:// beginnen.";

    /// <summary>Stellt das Ereignis zum Versand bereit und kehrt sofort zurück.</summary>
    public void Enqueue(WebhookEvent item) => _queue.Writer.TryWrite(item);

    /// <summary>Läuft, bis die App endet.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        await foreach (var item in _queue.Reader.ReadAllAsync(ct))
        {
            for (var attempt = 0; ; attempt++)
            {
                var url = (await settings.GetSettingsAsync()).WebhookUrl;
                if (string.IsNullOrWhiteSpace(url)) break;

                try
                {
                    await SendAsync(url, item, ct);
                    break;
                }
                catch (WebhookException ex) when (attempt < RetryDelays.Length)
                {
                    _logger.LogInformation("Webhook {Event} kam nicht an, neuer Versuch folgt: {Message}", item.Event, ex.Message);
                    await Task.Delay(RetryDelays[attempt], _clock, ct);
                }
                catch (WebhookException ex)
                {
                    _logger.LogWarning("Webhook {Event} kam nicht an: {Message}", item.Event, ex.Message);
                    break;
                }
            }
        }
    }

    /// <exception cref="WebhookException">Der Empfänger ist nicht erreichbar oder lehnt ab.</exception>
    public async Task SendAsync(string url, WebhookEvent item, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url)) throw new WebhookException("Es ist keine Adresse eingetragen.");
        if (GetProblem(url) is { } problem) throw new WebhookException(problem);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName).PostAsJsonAsync(url.Trim(), item, JsonSerializerOptions.Web, limit.Token);
            if (!response.IsSuccessStatusCode) throw new WebhookException($"Der Empfänger antwortet mit Code {(int)response.StatusCode}.");
        }
        catch (HttpRequestException ex)
        {
            throw new WebhookException("Der Empfänger ist nicht erreichbar.", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new WebhookException("Der Empfänger hat nicht rechtzeitig geantwortet.", ex);
        }
    }
}
