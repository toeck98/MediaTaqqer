using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;

namespace MediaTaqqer.Services.Access;

/// <summary>
/// Das eine Passwort für MediaTaqqer. Ohne Datei ist die Anmeldung aus. Es liegt nicht in den Einstellungen, damit ein
/// älteres, noch offenes Einstellungsformular es nicht zurückdreht und es sich bei Verlust durch Löschen der Datei entfernen lässt.
/// </summary>
public sealed class AccessPassword
{
    public const string FileName = "password.json";
    public const int MinimumLength = 8;

    /// <summary>Begrenzt die Rechenzeit, die eine Anfrage mit riesigem Passwort auslösen kann.</summary>
    public const int MaximumLength = 200;

    private sealed record Stored(string Hash, string Stamp);

    private readonly PasswordHasher<AccessPassword> _hasher = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _filePath;
    private volatile Stored? _stored;

    public AccessPassword(string filePath, ILogger<AccessPassword> logger)
    {
        _filePath = filePath;
        _stored = Load(logger);
    }

    public bool IsSet => _stored != null;

    /// <summary>Wechselt mit jedem neuen Passwort. Anmeldungen mit einem älteren Stempel gelten nicht mehr.</summary>
    public string? Stamp => _stored?.Stamp;

    public event Action? OnChanged;

    private Stored? Load(ILogger logger)
    {
        try
        {
            if (!File.Exists(_filePath)) return null;

            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(_filePath));
            if (stored is { Hash.Length: > 0, Stamp.Length: > 0 }) return stored;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogError(ex, "Die Passwortdatei ist nicht lesbar");
        }

        // Eine kaputte Datei darf die Anmeldung nicht abschalten
        logger.LogError("MediaTaqqer bleibt gesperrt, bis {File} gelöscht oder repariert und MediaTaqqer neu gestartet ist", FileName);
        return new Stored(string.Empty, NewStamp());
    }

    /// <summary>Prüft das Passwort. Es läuft immer nur eine Prüfung, das bremst auch verteiltes Durchprobieren.</summary>
    public async Task<bool> VerifyAsync(string? password, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(password) || password.Length > MaximumLength) return false;

        await _lock.WaitAsync(ct);
        try
        {
            return _stored is { Hash.Length: > 0 } stored &&
                   await Task.Run(() => _hasher.VerifyHashedPassword(this, stored.Hash, password), CancellationToken.None) != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Setzt oder ändert das Passwort. Alle bestehenden Anmeldungen enden damit.</summary>
    /// <exception cref="ArgumentException">Das Passwort ist zu kurz oder zu lang.</exception>
    public async Task SetAsync(string password)
    {
        if (password.Length is < MinimumLength or > MaximumLength)
        {
            throw new ArgumentException($"Das Passwort braucht {MinimumLength} bis {MaximumLength} Zeichen.", nameof(password));
        }

        await _lock.WaitAsync();
        try
        {
            var stored = await Task.Run(() => new Stored(_hasher.HashPassword(this, password), NewStamp()));
            await WriteAsync(JsonSerializer.Serialize(stored));
            _stored = stored;
        }
        finally
        {
            _lock.Release();
        }

        OnChanged?.Invoke();
    }

    /// <summary>Schaltet die Anmeldung ab.</summary>
    public async Task RemoveAsync()
    {
        await _lock.WaitAsync();
        try
        {
            File.Delete(_filePath);
            _stored = null;
        }
        finally
        {
            _lock.Release();
        }

        OnChanged?.Invoke();
    }

    private async Task WriteAsync(string json)
    {
        var tempPath = _filePath + ".tmp";
        File.Delete(tempPath);

        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        await using (var writer = new StreamWriter(tempPath, options))
        {
            await writer.WriteAsync(json);
        }

        File.Move(tempPath, _filePath, overwrite: true);
    }

    private static string NewStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}
