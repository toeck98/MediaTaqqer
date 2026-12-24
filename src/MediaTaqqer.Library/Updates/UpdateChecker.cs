using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Updates;

/// <summary>Merkt sich, welche Versionen es gibt.</summary>
public sealed class UpdateChecker(ReleaseFeed feed, AppInfo app, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private volatile IReadOnlyList<AppRelease> _releases = [];

    /// <summary>Kommt aus einem Hintergrund-Thread.</summary>
    public event Action? OnChanged;

    public IReadOnlyList<AppRelease> Releases => _releases;
    public DateTimeOffset? CheckedAt { get; private set; }
    public string? Error { get; private set; }

    /// <summary>Die neueste Version, wenn sie neuer ist als die laufende.</summary>
    public AppRelease? Available => Releases.FirstOrDefault() is { } latest && latest.Version > Normalize(app.Version) ? latest : null;

    /// <summary>Fehler landen in <see cref="Error"/>, die zuletzt bekannten Versionen bleiben dann stehen.</summary>
    public async Task CheckAsync(CancellationToken ct = default)
    {
        try
        {
            _releases = await feed.GetReleasesAsync(ct);
            CheckedAt = _clock.GetUtcNow();
            Error = null;
        }
        catch (UpdateException ex)
        {
            Error = ex.Message;
        }

        OnChanged?.Invoke();
    }

    /// <summary>Ohne die vierte Stelle, die .NET ergänzt. Mit ihr gälte 2.5.0.0 als neuer als 2.5.0.</summary>
    private static Version Normalize(Version version) => new(version.Major, version.Minor, version.Build);
}
