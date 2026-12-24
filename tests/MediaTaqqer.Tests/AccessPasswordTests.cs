using MediaTaqqer.Services.Access;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Tests;

public sealed class AccessPasswordTests : IDisposable
{
    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private const string Secret = "richtig langes Passwort";

    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private AccessPassword Open() => new(_temp.Combine(AccessPassword.FileName), NullLogger<AccessPassword>.Instance);

    [Fact]
    public async Task Password_SurvivesRestartWithoutBeingStoredInPlainText()
    {
        Assert.False(Open().IsSet);
        await Open().SetAsync(Secret);

        var reopened = Open();
        Assert.True(reopened.IsSet);
        Assert.True(await reopened.VerifyAsync(Secret));
        Assert.False(await reopened.VerifyAsync(Secret + "x"));
        Assert.False(await reopened.VerifyAsync(null));
        Assert.DoesNotContain(Secret, File.ReadAllText(_temp.Combine(AccessPassword.FileName)));
    }

    [Fact]
    public async Task ChangingThePassword_ChangesTheStamp()
    {
        var password = Open();
        await password.SetAsync(Secret);
        var stamp = password.Stamp;

        await password.SetAsync(Secret);

        Assert.NotEqual(stamp, password.Stamp);
    }

    [Fact]
    public async Task ShortPassword_IsRejected()
    {
        var password = Open();
        await Assert.ThrowsAsync<ArgumentException>(() => password.SetAsync("kurz"));
        Assert.False(password.IsSet);
    }

    [Fact]
    public async Task RemovedPassword_StaysOff()
    {
        var password = Open();
        await password.SetAsync(Secret);
        await password.RemoveAsync();

        Assert.False(password.IsSet);
        Assert.False(Open().IsSet);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ kaputt")]
    [InlineData("{}")]
    [InlineData("""{"Hash":"kein Base64!","Stamp":"x"}""")]
    public async Task DamagedFile_KeepsMediaTaqqerLocked(string content)
    {
        File.WriteAllText(_temp.Combine(AccessPassword.FileName), content);

        var password = Open();

        Assert.True(password.IsSet);
        Assert.False(await password.VerifyAsync(""));
        Assert.False(await password.VerifyAsync(Secret));
    }

    [Fact]
    public async Task LoginGuard_BlocksOneSourceAfterTooManyAttempts()
    {
        var password = Open();
        await password.SetAsync(Secret);
        var time = new ManualTime();
        var guard = new LoginGuard(password, time);

        for (var i = 0; i < LoginGuard.FreeAttempts; i++) Assert.Null((await guard.TryAsync("a", "falsch")).Wait);

        // Auch das richtige Passwort hilft während der Wartezeit nicht, andere Adressen sind nicht betroffen
        Assert.Equal(TimeSpan.FromSeconds(30), (await guard.TryAsync("a", Secret)).Wait);
        Assert.True((await guard.TryAsync("b", Secret)).Success);

        time.Now += TimeSpan.FromSeconds(31);
        Assert.Null((await guard.TryAsync("a", "falsch")).Wait);
        Assert.Equal(TimeSpan.FromSeconds(60), (await guard.TryAsync("a", "falsch")).Wait);

        time.Now += TimeSpan.FromSeconds(61);
        Assert.True((await guard.TryAsync("a", Secret)).Success);
        Assert.Null((await guard.TryAsync("a", "falsch")).Wait);
    }

    [Theory]
    [InlineData("/history?x=1", "/history?x=1")]
    [InlineData("/", "/")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("https://example.org", "/")]
    [InlineData("//example.org", "/")]
    [InlineData("/\\example.org", "/")]
    [InlineData("/\t/example.org", "/")]
    [InlineData("history", "/")]
    public void ReturnUrl_StaysInsideMediaTaqqer(string? returnUrl, string expected) =>
        Assert.Equal(expected, AccessSetup.GetSafeReturnUrl(returnUrl));
}
