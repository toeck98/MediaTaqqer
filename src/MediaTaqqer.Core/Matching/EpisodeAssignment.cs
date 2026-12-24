using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Matching;

/// <summary>
/// Ausdrückliche Zuordnung einer Datei zu einer Folge. Ersetzt die frühere Paarung über die Listenposition:
/// Fehlt eine Folge oder eine Datei, verrutscht dadurch nie eine andere Zuordnung.
/// </summary>
/// <param name="File">Die umzubenennende Datei.</param>
/// <param name="Episode">Zugeordnete Folge, <c>null</c> = offen (Datei wird nicht umbenannt).</param>
/// <param name="Reason">Bei offener Zuordnung der Grund im Klartext.</param>
/// <param name="IsManual">True, wenn der Benutzer die Zuordnung selbst gesetzt oder gelöst hat.</param>
public sealed record EpisodeAssignment(
    MediaFile File,
    Episode? Episode,
    string? Reason = null,
    bool IsManual = false);
