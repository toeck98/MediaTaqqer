using System.Net;
using System.Text.Json;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Webhooks;

namespace MediaTaqqer.Library.Tests;

public sealed class WebhookSenderTests : IDisposable
{
    private const string Url = "http://ha:8123/api/webhook/geheim";
    private readonly TempDirectory _temp = new();
    private readonly TaskCompletionSource<string> _received = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private HttpStatusCode _status = HttpStatusCode.OK;

    public void Dispose() => _temp.Dispose();

    private WebhookSender Create(out SettingsService settings)
    {
        settings = new SettingsService(_temp.Combine("settings.json"));
        return new WebhookSender(new StubHttpClientFactory
        {
            Responder = request =>
            {
                _received.TrySetResult(request.Content!.ReadAsStringAsync().Result);
                return new HttpResponseMessage(_status);
            }
        }, settings);
    }

    [Fact]
    public async Task QueuedEvents_ArriveAsJson()
    {
        var sender = Create(out var settings);
        await settings.SaveSettingsAsync(new AppSettings { WebhookUrl = Url });
        using var stop = new CancellationTokenSource();
        var running = sender.RunAsync(stop.Token);

        sender.Enqueue(new WebhookEvent("job_finished", "warning", "Titel", "Text", ["a: b"]));

        var json = JsonDocument.Parse(await _received.Task.WaitAsync(TimeSpan.FromSeconds(10))).RootElement;
        Assert.Equal("job_finished", json.GetProperty("event").GetString());
        Assert.Equal("warning", json.GetProperty("state").GetString());
        Assert.Equal("a: b", json.GetProperty("errors")[0].GetString());
        Assert.Equal("MediaTaqqer", json.GetProperty("app").GetString());
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ha:8123")]
    [InlineData("file:///etc/passwd")]
    [InlineData(Url)]
    public async Task Problems_NeverNameTheAddress(string url)
    {
        _status = HttpStatusCode.InternalServerError;

        var ex = await Assert.ThrowsAsync<WebhookException>(() => Create(out _).SendAsync(url, new WebhookEvent("test", "success", "", "")));

        Assert.DoesNotContain("geheim", ex.ToString());
    }
}
