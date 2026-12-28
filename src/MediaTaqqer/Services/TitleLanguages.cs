namespace MediaTaqqer.Services;

/// <summary>Sprachen, in denen Titel von TMDb gewählt werden können, global und je Kategorie.</summary>
public static class TitleLanguages
{
    public static IReadOnlyList<string> Codes { get; } = ["de-DE", "en-US", "fr-FR", "es-ES"];

    /// <summary>Anzeigename, z. B. „Deutsch (de-DE)“. Anderes erscheint, wie es in den Einstellungen steht.</summary>
    public static string Describe(string code) => code switch
    {
        "de-DE" => "Deutsch (de-DE)",
        "en-US" => "Englisch (en-US)",
        "fr-FR" => "Französisch (fr-FR)",
        "es-ES" => "Spanisch (es-ES)",
        _ => code
    };
}
