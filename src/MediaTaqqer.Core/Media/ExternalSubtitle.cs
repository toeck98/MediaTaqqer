namespace MediaTaqqer.Core.Media;

/// <summary>
/// Eine Untertiteldatei neben dem Video. Sprache und Merkmale stammen aus dem Dateinamen
/// (z. B. „Film.de.forced.srt“), so wie Jellyfin sie auch liest.
/// </summary>
/// <param name="FileName">Dateiname ohne Pfad.</param>
/// <param name="Language">Sprachcode in einheitlicher Form oder <c>null</c>, wenn der Name keinen enthält.</param>
/// <param name="IsForced">Nur erzwungene Untertitel.</param>
public record ExternalSubtitle(string FileName, string? Language, bool IsForced);
