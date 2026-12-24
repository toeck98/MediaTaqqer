namespace MediaTaqqer.Services.Access;

/// <param name="Wait">So lange nimmt MediaTaqqer von dieser Stelle keinen Versuch mehr an.</param>
public sealed record LoginResult(bool Success, TimeSpan? Wait = null)
{
    public string Message => Wait is { } wait
        ? $"Zu viele Versuche. Bitte in {FormatWait(wait)} erneut versuchen."
        : "Das Passwort stimmt nicht.";

    private static string FormatWait(TimeSpan wait) =>
        wait <= TimeSpan.FromSeconds(90) ? $"{Math.Ceiling(wait.TotalSeconds)} Sekunden" : $"{Math.Ceiling(wait.TotalMinutes)} Minuten";
}

/// <summary>Bremst Durchprobieren: Nach fünf Fehlversuchen von einer Adresse folgt eine Wartezeit, die sich jedes Mal verdoppelt.</summary>
public sealed class LoginGuard(AccessPassword password, TimeProvider? timeProvider = null)
{
    public const int FreeAttempts = 5;
    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromHours(1);

    private sealed record Failures(int Count, DateTimeOffset Last, DateTimeOffset BlockedUntil);

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Failures> _failures = [];

    /// <param name="source">Woher der Versuch kommt, z. B. die IP-Adresse.</param>
    public async Task<LoginResult> TryAsync(string source, string? candidate, CancellationToken ct = default)
    {
        // Vorab als Fehlversuch zählen: Sonst kämen viele gleichzeitige Anfragen an der Grenze vorbei
        if (CountAttempt(source) is { } wait) return new LoginResult(false, wait);
        if (!await password.VerifyAsync(candidate, ct)) return new LoginResult(false);

        lock (_lock)
        {
            _failures.Remove(source);
        }

        return new LoginResult(true);
    }

    private TimeSpan? CountAttempt(string source)
    {
        lock (_lock)
        {
            var now = _timeProvider.GetUtcNow();
            foreach (var old in _failures.Where(f => f.Value.Last + ForgetAfter < now).Select(f => f.Key).ToList())
            {
                _failures.Remove(old);
            }

            var known = _failures.GetValueOrDefault(source);
            if (known != null && known.BlockedUntil > now) return known.BlockedUntil - now;

            var count = (known?.Count ?? 0) + 1;
            _failures[source] = new Failures(count, now, count < FreeAttempts ? now : now + GetWait(count));
            return null;
        }
    }

    private static TimeSpan GetWait(int count)
    {
        var wait = FirstWait * Math.Pow(2, Math.Min(count - FreeAttempts, 10));
        return wait < LongestWait ? wait : LongestWait;
    }
}
