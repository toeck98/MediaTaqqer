using System.Net.Sockets;
using System.Net;
using System.Text;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;
using TMDbLib.Client;

namespace MediaTaqqer.Library.Tests;

/// <summary>Lokaler Ersatz für api.themoviedb.org: antwortet auf jede Anfrage gleich, geht also nie ins Internet.</summary>
public sealed class StubTmdbServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _address;

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public string Body { get; set; } = "{}";

    public StubTmdbServer()
    {
        _address = $"127.0.0.1:{GetFreePort()}";
        _listener.Prefixes.Add($"http://{_address}/");
        _listener.Start();
        _ = AnswerAsync();
    }

    public TMDbService CreateService(SettingsService settings) =>
        new(settings, apiKey => new TMDbClient(apiKey, useSsl: false, baseUrl: _address));

    private async Task AnswerAsync()
    {
        try
        {
            while (true)
            {
                var context = await _listener.GetContextAsync();
                context.Response.StatusCode = (int)Status;
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(Body));
                context.Response.Close();
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
        {
            // Server wurde beendet
        }
    }

    private static int GetFreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    public void Dispose() => _listener.Close();
}
