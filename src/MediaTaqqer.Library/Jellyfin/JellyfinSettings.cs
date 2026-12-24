namespace MediaTaqqer.Library.Jellyfin;

/// <summary>Verbindung zu einem Jellyfin-Server.</summary>
public sealed class JellyfinSettings
{
    /// <summary>Adresse wie im Browser, z. B. „http://server:8096“. Leer heißt: keine Verbindung.</summary>
    public string Url { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Jellyfin nach jeder Änderung an der Bibliothek die betroffenen Pfade nennen.</summary>
    public bool ReportChanges { get; set; } = true;

    /// <summary>Wo Jellyfin die Ordner der Bibliothek sieht. Ohne Eintrag gilt derselbe Pfad.</summary>
    public List<JellyfinPath> Paths { get; set; } = [];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ApiKey);

    public string? GetRemotePath(string libraryPath) => Paths.Find(p => p.Local == libraryPath)?.Remote is { Length: > 0 } remote ? remote : null;

    /// <summary>Was an den Angaben nicht stimmt, oder <c>null</c>. Ganz leer ist in Ordnung.</summary>
    public string? GetProblem()
    {
        if (string.IsNullOrWhiteSpace(Url)) return null;
        if (!IsWebAddress(Url)) return "Die Adresse von Jellyfin muss mit http:// oder https:// beginnen.";
        return string.IsNullOrWhiteSpace(ApiKey) ? "Für Jellyfin fehlt der API-Schlüssel." : null;
    }

    internal static bool IsWebAddress(string text) => Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    public JellyfinSettings Clone()
    {
        var copy = (JellyfinSettings)MemberwiseClone();
        copy.Paths = Paths.Select(p => new JellyfinPath { Local = p.Local, Remote = p.Remote }).ToList();
        return copy;
    }
}

/// <summary>Derselbe Ordner aus Sicht von MediaTaqqer und von Jellyfin.</summary>
public sealed class JellyfinPath
{
    public string Local { get; set; } = string.Empty;
    public string Remote { get; set; } = string.Empty;
}
