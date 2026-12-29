# Plan 03 – Intelligente Speicherverteilung über mehrere Festplatten

> **Status:** Entwurf vom 28.12.2026 auf dem Stand v2.5.0. **V1 ist umgesetzt** (28.12.2026), **V2 ist umgesetzt** (29.12.2026), beides
> noch nicht veröffentlicht. V3 steht aus. Entscheidungen in [Abschnitt 10](#10-entscheidungen) sind teilweise offen.
> Baut auf [Plan 01](01-version-2.md) auf und berührt Plan 02 (`02-benutzerdefinierte-kategorien.md`). Der lag beim Schreiben noch
> nicht vor, die Annahmen dazu stehen in [Abschnitt 5](#5-zusammenspiel-mit-benutzerdefinierten-kategorien).

## 1. Zielbild

Eine Bibliothek darf sich über beliebig viele Ordner auf verschiedenen Festplatten erstrecken. Beim Einsortieren entscheidet
MediaTaqqer selbst, wohin etwas kommt, und sagt warum:

1. **Vorhandenes bleibt zusammen:** Neue Folgen kommen zur bestehenden Serie, eine weitere Fassung zum bestehenden Film.
2. **Neues wird verteilt:** Ein neuer Titel kommt auf die Platte, die zur eingestellten Strategie passt. Vorgabe ist die mit dem
   meisten freien Speicher.
3. **Der ganze Stapel zählt:** Geplant wird mit dem Platz, der nach allen vorgesehenen Dateien übrig ist, nicht mit dem von jetzt.

**Leitregel:** Lieber nachfragen als eine Serie zerreißen. Ein Titel wird nie ohne Bestätigung auf zwei Platten verteilt.

### Nicht-Ziele

- Kein Speicherverbund. Dafür gibt es mergerfs, RAID, ZFS oder Unraid. MediaTaqqer sieht einen Verbund als eine Platte.
- Kein automatisches Umschichten des Bestands. „Serie auf andere Platte umziehen“ wäre ein eigener Plan (S9).
- Keine Rücksicht auf Geschwindigkeit, Alter oder Zustand einer Platte.

## 2. Ist-Zustand

### 2.1 Wie das Ziel heute entsteht

| Schritt | Ort | Verhalten |
|---|---|---|
| Zielordner | [`LibrarySettings`](../../src/MediaTaqqer.Core/Import/ImportSettings.cs) in `AppSettings.Libraries` | Liste aus `Kind` (`MediaKind.Show`/`Movie`) und `Path`. **Mehrere Ordner je Art sind schon möglich.** |
| Prüfung beim Speichern | [`ImportSettingsValidator`](../../src/MediaTaqqer.Library/Settings/ImportSettingsValidator.cs) | Leere und doppelte Pfade, Überschneidung mit dem Eingang. Ineinander liegende Zielordner fallen nicht auf. |
| Vorhandenen Titel suchen | `ImportPlanner.FindTitleFolder` in [`ImportPlanner`](../../src/MediaTaqqer.Library/Import/ImportPlanner.cs) | Fragt [`LibraryIndex`](../../src/MediaTaqqer.Core/Import/LibraryIndex.cs)`.Find` in **allen** Ordnern der Art (ID, Name und Jahr, NFO), danach `LibraryCatalog.FindTitles` |
| Mehrere Treffer | ebenda | Vorschlag ist der erste, Stufe „Prüfen“, Auswahl über `FolderAlternatives` |
| Neuer Titel | ebenda | `selection.LibraryPath`, sonst **`libraries[0]`**. Freier Platz spielt keine Rolle. |
| Staffelordner | `LibraryIndex.FindSeasonFolder`, `GetSeasonFolderLike` | Sucht nur im gewählten Serienordner |
| Vorhandene Folge | `ImportPlanner.FindExistingAsync` | Sucht nur im gewählten Staffelordner |
| Von Hand ändern | [`AssignTitleDialog`](../../src/MediaTaqqer/Components/Shared/AssignTitleDialog.razor), `InboxSession.SetFolderAsync` | Gilt für alle Dateien des Titels. Für einen vorhandenen Titel ist nur einer seiner Ordner wählbar. |

Die Hälfte der gewünschten Funktion gibt es also schon: Neue Folgen finden ihre Serie auf jeder Platte. Es fehlen die Auswahl für
Neues, die Planung über den Stapel und der Umgang mit verteilten Serien.

### 2.2 Speicherprüfung und Verschieben

| Baustein | Verhalten |
|---|---|
| [`DiskSpace`](../../src/MediaTaqqer.Core/FileSystem/DiskSpace.cs) | `GetProblem` summiert den Bedarf je Einhängepunkt und lässt 200 MB Reserve. `IsSameVolume` vergleicht Einhängepunkte, `GetFreeBytes` nutzt `DriveInfo`. Unbekannter Platz blockiert nicht. |
| [`ImportExecutor`](../../src/MediaTaqqer.Library/Import/ImportExecutor.cs) | Ruft `GetProblem` **erst beim Start** auf. Reicht der Platz auf einer Platte nicht, bricht der ganze Stapel mit einer `IOException` ab. Untertitel zählen nicht mit. |
| [`FileTransfer`](../../src/MediaTaqqer.Core/FileSystem/FileTransfer.cs) | Gleicher Einhängepunkt: umbenennen. Sonst Kopie nach `*.mediataqqer-teil`, auf die Platte schreiben, Größe prüfen, umbenennen, Quelle löschen. |
| Ersetzen (`ImportExecutor.ImportAsync`) | Die neue Datei liegt vollständig daneben, dann geht die alte in den Papierkorb, dann wird getauscht |
| [`RecycleBin`](../../src/MediaTaqqer.Core/FileSystem/RecycleBin.cs) | Ein Papierkorb im Wurzelordner jeder **Freigabe** |
| [`IChangeJournal`](../../src/MediaTaqqer.Core/FileSystem/IChangeJournal.cs), [`OperationHistory`](../../src/MediaTaqqer.Library/History/OperationHistory.cs) | Jeder Schritt wird vorher angekündigt (`Begin`), dann bestätigt (`Complete`) oder gestrichen (`Discard`). `UndoAsync` geht die Schritte rückwärts durch. |
| [`FileAccessPolicy`](../../src/MediaTaqqer.Core/FileSystem/FileAccessPolicy.cs) | Erlaubt Zugriffe nur in Freigaben. Eine Freigabe darf mehrere Dateisysteme enthalten. |
| [`JobService`](../../src/MediaTaqqer/Services/Jobs/JobService.cs) | Zwei Spuren laufen **nebeneinander**. Während des Einsortierens kann ein Remux dieselbe Platte füllen. |
| [`JellyfinUpdater`](../../src/MediaTaqqer.Library/Jellyfin/JellyfinUpdater.cs) | Erhält über `OperationHistory.OnFilesChanged` alte und neue Pfade. [`JellyfinPathMapper`](../../src/MediaTaqqer.Library/Jellyfin/JellyfinPathMapper.cs) übersetzt je Zielordner, funktioniert also schon mit mehreren Platten. |

### 2.3 Befunde

| Nr. | Befund | Folge | Nachweis |
|---|---|---|---|
| **B1** | Neue Titel kommen immer in den ersten Zielordner. | Platte 1 läuft voll, die übrigen bleiben leer. | Code |
| **B2** | `ImportPlanner.GetIndex` erkennt nur fehlende Ordner. Den Grundsatz „plötzlich leer heißt Laufwerk fehlt“ kennt nur `LibraryScanner.FindTitles`. | Ist eine Platte nicht eingehängt, gilt die Serie als neu und landet auf dem Systemlaufwerk unter dem leeren Einhängepunkt. | Code |
| **B3** | Bei einer verteilten Serie prüft der Eingang nur den gewählten Ordner auf vorhandene Folgen. | Dieselbe Folge kann auf zwei Platten landen. | Code |
| **B4** | Fehlt ein Zielordner, sind **alle** Titel dieser Art gesperrt, auch solche, die auf einer anderen Platte gefunden wurden. | Je mehr Platten, desto öfter steht der Eingang still. | Code |
| **B5** | `OperationHistory.UndoStepAsync` nutzt `File.Move`. Über eine Dateisystemgrenze kopiert .NET dabei **direkt unter dem Zielnamen**. | Rückgängig ohne Zwischennamen, Speicherprüfung und Abbruch. Ein Absturz hinterlässt eine halbe Datei mit richtigem Namen. | Unter Linux gemessen |
| **B6** | Umfasst eine Freigabe mehrere Dateisysteme, liegt der Papierkorb auf dem falschen. Im Container ist das mit der Vorgabe `/media` und Platten unter `/media/…` der Normalfall. | Jedes Ersetzen kopiert Gigabytes auf das Laufwerk von `/media`, oft die Systemplatte. Wegwerfen ist dann kein Umbenennen mehr. | Code und B5 |
| **B7** | Nach einem Absturz zwischen Kopie und Löschen der Quelle liegen beide Dateien da. `EnsureFree` lehnt das Zurücknehmen dann ab. Reste (`*.mediataqqer-teil`) räumt niemand weg. | Doppelt belegter Platz, Handarbeit nötig. | Code |
| **B8** | `FileTransfer.CopyAsync` erhält die Änderungszeit, nicht aber die Unix-Rechte. `LibraryRemuxer.KeepAttributes` erhält beides. | Rechte hängen davon ab, auf welcher Platte das Ziel liegt. | Code |
| **B9** | Zwei Zielordner auf derselben Platte mit eigenen Einhängepunkten zählen in `DiskSpace` als zwei Platten. | Der freie Platz wird doppelt verplant. | Code |

B2, B3 und B5 bis B7 sind Fehler, die es heute schon gibt. Mit mehreren Platten treten sie regelmäßig auf und gehören deshalb **vor**
die Verteilung (Meilenstein V1).

> **Stand nach V1:** B2 bis B9 sind behoben. Die Abschnitte 2.1 bis 2.3 beschreiben weiterhin den Stand davor. B1 ist seit V2 behoben.

## 3. Entscheidungslogik

### 3.1 Reihenfolge

Entschieden wird **je Titel**, nie je Datei. Die erste zutreffende Regel gilt.

| Nr. | Regel | Ziel | Stufe |
|---|---|---|---|
| 1 | Jemand hat das Ziel von Hand gewählt | Die Wahl | unverändert |
| 2 | Der Film ist vorhanden (bessere Datei, weitere Fassung, weitere CD) | Sein Ordner. Jellyfin fasst Fassungen nur im selben Ordner zusammen. | unverändert |
| 3 | Der Film liegt lose in einer Bibliothek (`CatalogTitle.IsLooseFile`) | Neuer Ordner in **derselben** Bibliothek | Prüfen, wie heute |
| 4 | Die Serie ist auf genau einer Platte vorhanden | Ihr Ordner | unverändert |
| 5 | Die Serie ist auf mehrere Platten verteilt | Siehe 3.2 | Siehe 3.2 |
| 6 | Der Titel ist neu | Strategie, siehe 3.3 | unverändert |

Die Regeln 1 bis 5 gelten auch dann, wenn eine andere Platte mehr Platz hat. „Unverändert“ heißt: Die Zielwahl macht die Zuordnung
nicht unsicherer.

### 3.2 Verteilte Serien

Hier wird je Staffel entschieden:

1. Die Folge ist schon vorhanden: ihr Ordner, damit „Ersetzen“ am selben Ort bleibt.
2. Die Staffel liegt auf genau einer Platte: diese. Das ist eindeutig, die Stufe bleibt unverändert.
3. Neue Staffel: die Platte mit der **höchsten vorhandenen Staffel**, denn dort wurde die Serie zuletzt fortgesetzt. Specials zählen
   dabei nicht. Stufe „Prüfen“.
4. Dieselbe Staffel liegt auf mehreren Platten: die mit den meisten Folgen **dieser** Staffel, bei Gleichstand die mit mehr freiem
   Speicher. Stufe „Prüfen“.

`FindExistingAsync` prüft künftig den passenden Staffelordner **auf allen Platten** (B3). Die Titelseite zeigt „liegt auf 2 Platten“
mit Staffeln je Platte. Heute steht in `LibraryPage` nur „liegt noch woanders“.

Mehrere passende Ordner auf **derselben** Bibliotheksebene („Dark“ neben „Dark (2017)“) bleiben wie heute eine Rückfrage. Das ist eine
Unklarheit bei der Benennung, keine Verteilung.

### 3.3 Strategien für neue Titel

Zur Wahl stehen nur Zielordner, die erreichbar und beschreibbar sind und auf denen der **ganze Titel** samt Reserve Platz hat. Bei
„Hardlink“ kommen nur Ordner auf demselben Laufwerk wie der Eingang in Frage.

| Strategie | Wählt | Geeignet für |
|---|---|---|
| **Meister freier Speicher** (Vorgabe) | Die meisten freien Bytes | Fast alle, verteilt gleichmäßig nach Platz |
| **Höchster freier Anteil** | Den höchsten Prozentsatz | Verschieden große Platten, die gleich voll werden sollen |
| **Der Reihe nach** | Den ersten Ordner der Liste mit genug Platz | Eine Platte nach der anderen füllen (Priorität und Fill-First), übrige Platten können ruhen |
| **Nachfragen** | Schlägt den meisten freien Speicher vor, Stufe „Prüfen“ | Volle Kontrolle; automatisches Einsortieren wartet dann bei neuen Titeln |

Eine eigene Strategie „vollste Platte zuerst“ entfällt. „Der Reihe nach“ erreicht dasselbe vorhersehbarer. Bei Gleichstand entscheidet
die Reihenfolge in der Liste, das Ergebnis ist also immer dasselbe.

**Beispiel** mit 20 GB Reserve. Serien 1 hat 400 GB von 4 TB frei, Serien 2 hat 900 GB von 8 TB. Neu sind A (300 GB), B (250 GB) und
C (200 GB):

| Strategie | A | B | C | Danach frei (1 / 2) |
|---|---|---|---|---|
| Meister freier Speicher | Serien 2 | Serien 2 | Serien 1 | 200 / 350 GB |
| Höchster freier Anteil | Serien 2 | Serien 1 | Serien 2 | 150 / 400 GB |
| Der Reihe nach | Serien 1 | Serien 2 | Serien 2 | 100 / 450 GB |

### 3.4 Reserve in zwei Stufen

| Grenze | Wert | Gilt für |
|---|---|---|
| **Reserve** (einstellbar) | Der größere Wert aus „X GB“ und „Y %“, Vorgabe 20 GB und 0 % | Neue Titel. Platten darunter scheiden aus. |
| **Untergrenze** (fest) | 200 MB, das heutige `DiskSpace.Reserve` | Alles |

Neue Folgen vorhandener Serien dürfen die Reserve aufbrauchen. Genau dafür ist sie da: Eine laufende Serie soll weiterwachsen können,
wenn die Platte für Neues schon zu voll ist. Der Hinweis lautet dann: „Nutzt die Reserve, danach sind 12 GB frei.“

### 3.5 Den ganzen Stapel planen

Der Platz wird **einmal je Einlesen** gemessen und wie ein Konto geführt. Alle Kategorien auf derselben Platte teilen sich ein Konto.

1. **Vorhandene Titel zuerst.** Ihr Ziel steht fest, ihr Bedarf wird abgebucht.
2. **Dann neue Titel,** zuerst die sicher erkannten, darin die größten zuerst, dann nach Name. Die Strategie rechnet mit dem Stand
   **nach** den bisherigen Buchungen.
3. Je Titel zählen Videos und Untertitel. Nicht gezählt wird, was liegen bleibt: Beifang, Übersprungenes, bereits Einsortiertes.
4. Verschieben auf demselben Laufwerk und Hardlinks kosten nichts.
5. Beim Ersetzen zählt die neue Datei voll. Die alte liegt im Papierkorb **derselben** Platte und macht dort erst nach Ablauf der
   Aufbewahrung Platz.

| Ergebnis | Verhalten |
|---|---|
| Passt | Wie zugeordnet |
| Passt allein, aber nicht zusammen mit dem Rest | „Prüfen“, nicht vorausgewählt: „Passt nur, wenn anderes liegen bleibt.“ |
| Neuer Titel passt auf keine Platte ganz | „Gesperrt“ mit Fehlbetrag der besten Platte. Er wird **nicht** aufgeteilt. |
| Vorhandene Serie, ihre Platte ist voll | Folgen der Reihe nach, solange sie passen, der Rest „Gesperrt“: „Auf Serien 1 fehlen 12 GB.“ Dazu das Angebot, von Hand auf eine andere Platte auszuweichen, und die Größe des Papierkorbs, falls er etwas bringt. |

Haken verändern den Plan nicht. Stattdessen rechnet die Seite laufend mit, was die **aktuelle Auswahl** belegt. Passt sie nicht, ist
„Einsortieren“ aus und nennt den Grund.

**Ausgeführt wird, was angezeigt wurde.** Der Ausführende weicht nie selbst auf eine andere Platte aus. Er prüft vor jeder Datei erneut
den Platz, denn in der anderen Spur kann ein Remux laufen. Reicht er nicht, scheitert diese Datei mit eigener Meldung, Dateien für andere
Platten laufen weiter. Das ersetzt den heutigen Abbruch des ganzen Stapels.

### 3.6 Volle, fehlende und leere Platten

| Zustand | Erkennung | Verhalten |
|---|---|---|
| Nicht erreichbar | Ordner fehlt, Lesefehler oder keine Antwort in 15 s (wie `SystemCheck.FolderTimeout`) | Scheidet für Neues aus, siehe unten |
| **Plötzlich leer** | Weder Titelordner noch Videos, das Verzeichnis kennt dort aber Titel | Gilt als nicht erreichbar, gleiche Regel und gleicher Text wie im `LibraryScanner` |
| Leer und unbekannt | Leer, das Verzeichnis kennt dort nichts, und es gibt weitere Zielordner derselben Art | „Prüfen“ für jeden neuen Titel, egal wohin er käme: „Serien 3 ist noch leer. Ist das Laufwerk eingehängt?“ Nach dem ersten Titel dort erledigt sich die Frage. |
| Schreibgeschützt | `IFileAccessPolicy` oder Schreibversuch in der Systemprüfung | Scheidet für Neues aus. Vorhandene Titel dort: „Gesperrt“. |
| Freier Platz unbekannt | `GetFreeBytes` liefert `null` | Nur gewählt, wenn keine Platte mit bekanntem Platz passt, dann „Prüfen“ |

Verwaltungsordner wie `lost+found` zählen nicht als Inhalt (`MediaFolders.IsHidden`). Eine frisch formatierte ext4-Platte gälte sonst nie
als leer.

Fehlt eine Platte, ist nicht mehr alles gesperrt (B4):

| Lage | Stufe |
|---|---|
| Titel auf einer erreichbaren Platte gefunden, das Verzeichnis kennt ihn auf der fehlenden nicht | unverändert |
| Das Verzeichnis kennt den Titel auf der fehlenden Platte | Gesperrt: „Dark liegt auch auf Serien 2, das gerade fehlt.“ |
| Titel nirgends gefunden, das Verzeichnis kennt andere Titel auf der fehlenden Platte | Prüfen: „Serien 2 fehlt gerade. Dort ist kein Titel dieses Namens bekannt.“ |
| Titel nirgends gefunden, die fehlende Platte wurde nie eingelesen | Gesperrt, wie heute |

## 4. Architektur

### 4.1 Bausteine

| Projekt | Baustein | Aufgabe |
|---|---|---|
| Core `FileSystem/` | `Volume`, `DiskSpace` (erweitert) | Welche Platte, wie groß, wie viel frei |
| Core `Placement/` (neu) | `PlacementStrategy`, `StorageTarget`, `SpaceBudget`, `PlacementPlanner` | Reine Entscheidung ohne Dateizugriff, vollständig mit Tabellentests prüfbar |
| Core `Import/` | `LibraryIndex` (erweitert) | `IsEmpty`, Staffeln und Folgenzahl eines Serienordners |
| Library `Import/` | `ImportPlanner`, `ImportExecutor`, `InboxSession` (erweitert) | Stand erfassen, Planung aufrufen, ausführen |
| Library `Settings/` | `PlacementSettings`, `StorageCategory` | Einstellungen und Übersetzung von `MediaKind` bzw. Kategorie |
| Web | Eingang, Einstellungen, Systemprüfung | Nur Anzeige und Eingabe |

Ein neues Interface ist nicht nötig. `DiskSpace` hat bereits überschreibbare Methoden, und vier Testklassen nutzen sie.

```csharp
/// <param name="Id">Gleich, wenn zwei Einhängepunkte sich denselben Speicher teilen.</param>
public sealed record Volume(string Mount, string Id, long? FreeBytes, long? TotalBytes);

public enum PlacementStrategy { MostFreeSpace, MostFreePercent, ListOrder, Ask }

/// <summary>Ein Zielordner, wie er beim Einlesen aussah.</summary>
public sealed record StorageTarget(string Path, Volume Volume, string? Problem, bool IsUnusedAndEmpty);

/// <summary>Ein neuer Titel mit allen Dateien, die er mitbringt.</summary>
public sealed record PlacementRequest(string TitleKey, string DisplayName, long Bytes, bool IsSure, IReadOnlyList<string> SourceMounts);

public sealed record Placement(string? TargetPath, string Reason, ImportIssue? Issue = null);
```

`SpaceBudget` führt die Konten je `Volume.Id` und beantwortet nur zwei Fragen: Passt das? Was bleibt übrig?

### 4.2 Ablauf in `ImportPlanner`

Heute plant `PlanAsync` jede Datei für sich. Künftig:

1. **Stand erfassen:** `LibrarySnapshot` enthält zusätzlich die `StorageTarget` je Zielordner. Solange nur an Entscheidungen gearbeitet
   wird, bleibt er gleich. Ziele springen beim Bearbeiten also nicht um.
2. **Nach Titel gruppieren:** Schlüssel ist (`Kind`, `TmdbId`), mit Plan 02 zusätzlich die Kategorie.
3. **Vorhandene Titel** nach 3.1 und 3.2 planen und abbuchen.
4. **Neue Titel** über `PlacementPlanner` verteilen.
5. Dateien wie bisher planen: Name, Untertitel, Rechte, Dubletten.

`ImportPlanItem` erhält `PlacementReason`, `TargetLibrary` und `RequiredBytes`. Die Begründung ist ein eigenes Feld und kein
`ImportIssue`: Ein Hinweis mit Stufe „Sicher“ erschiene in `Inbox.razor` heute rot.

**Neues Risiko durch die Verteilung:** Bisher bekam derselbe neue Titel immer denselben Pfad. Jetzt können zwei Eingangsordner oder ein
veralteter Plan ihn auf zwei Platten anlegen. Deshalb prüft `ImportExecutor` vor dem Anlegen eines neuen Titelordners, ob es ihn auf einer
anderen Platte der Kategorie inzwischen gibt. Dann scheitert die Datei: „Dark liegt inzwischen auf Serien 1. Bitte neu einlesen.“

### 4.3 Einstellungen

```json
"Libraries": [
  { "Kind": 0, "Path": "/media/platte1/serien" },
  { "Kind": 0, "Path": "/media/platte2/serien" }
],
"Placement": { "ShowStrategy": 0, "MovieStrategy": 0, "ReserveGigabytes": 20, "ReservePercent": 0 }
```

- `Libraries` bleibt, wie es ist. Die Reihenfolge der Liste ist die Priorität.
- Fehlt `Placement` in einer alten `settings.json`, gelten die Vorgaben. Eine Umstellung der Datei ist nicht nötig.
- **Geändertes Verhalten:** Wer schon mehrere Zielordner je Art hat, bekam Neues bisher immer in den ersten. Das gehört ins Changelog.
  Mit „Der Reihe nach“ bleibt es fast wie bisher.
- `ImportSettingsValidator` lehnt ineinander liegende Zielordner derselben Art ab, Reserven unter 0 und Prozentwerte über 50.

## 5. Zusammenspiel mit benutzerdefinierten Kategorien

Die Verteilung kennt weder „Serie“ noch „Film“, sondern nur einen Namen, eine Strategie und Ordner:

```csharp
/// <summary>Was die Verteilung über eine Kategorie wissen muss.</summary>
public sealed record StorageCategory(string Key, string Name, PlacementStrategy Strategy, IReadOnlyList<string> Folders);
```

Nur **eine** Methode übersetzt: `StorageCategories.For(AppSettings, TitleInfo)`. Heute liefert sie „Serien“ oder „Filme“, mit Plan 02 die
Kategorie des Titels. `PlacementPlanner`, `SpaceBudget` und der Ausführende bleiben dabei unverändert.

| Thema | Zuständig | Annahme an Plan 02 |
|---|---|---|
| Welche Kategorie hat der Titel? | Plan 02 | Steht fest, bevor die Verteilung beginnt |
| Welcher Ordner der Kategorie? | Plan 03 | Jede Kategorie hat 1 bis N Ordner in fester Reihenfolge |
| Strategie | Plan 03 | Wandert aus `PlacementSettings` an die Kategorie |
| Reserve | Plan 03 | Bleibt allgemein, denn sie gehört zur Platte und nicht zur Kategorie |
| Aufbau (Staffeln oder einzelner Film) | Plan 02 | Jede Kategorie beruht auf `MediaKind.Show` oder `MediaKind.Movie`. Davon hängt ab, ob 3.2 gilt. |

Zwei Regeln für das Zusammenspiel:

- **Vorhandenes schlägt die Kategorie:** Liegt eine Serie schon unter „Serien“, neue Folgen würden aber „Anime“ zugeordnet, bleibt sie, wo
  sie ist, mit Stufe „Prüfen“. Gesucht wird deshalb erst in der eigenen, dann in den übrigen Kategorien derselben Art.
- **Kategorien dürfen sich Platten teilen:** Das Konto hängt am `Volume`. „Anime“ und „Serien“ auf derselben Platte verplanen den Platz
  nicht doppelt.

**Reihenfolge:** V1 ist unabhängig und kann sofort beginnen. Für V2 ist es günstiger, wenn das Datenmodell aus Plan 02 schon steht. Sonst
zieht die Strategie später einmal um.

## 6. Dateisystem und Betriebssystem

### 6.1 Freier Speicher und gleiche Platte

Geteilter Speicher zählt, nicht das Gehäuse: Zwei Partitionen einer Festplatte sind zwei Konten, zwei Ordner auf einem Dateisystem eines.

| Umgebung | Freier Speicher | Gleicher Speicher (`Volume.Id`) |
|---|---|---|
| Linux | `DriveInfo` auf den **Einhängepunkt**. Für fehlende Pfade wirft es `DriveNotFoundException` (gemessen). | Gerätenummer `major:minor` aus `/proc/self/mountinfo` |
| Docker mit Bind-Mounts | Wie Linux, es zählt das Dateisystem des Hosts | Zwei Bind-Mounts derselben Platte tragen dieselbe Gerätenummer |
| Netzlaufwerk (NFS, SMB) | Was der Server meldet, oft der ganze Pool | Zwei Freigaben eines NAS haben **verschiedene** Nummern, daher die Zusatzregel unten |
| Windows, Laufwerk | `GetDiskFreeSpaceExW` | Kennung des Volumes. `FindFirstVolumeW` nennt auch Laufwerke, die in Ordner eingehängt sind. |
| Windows, UNC (`\\nas\serien`) | `DriveInfo` nimmt nur Laufwerksbuchstaben, daher `GetDiskFreeSpaceExW` | Freigabe, dazu die Zusatzregel |
| mergerfs, Unraid-Freigabe | Summe des Verbunds | Ein einziges Ziel. Mehrere Zielordner darin sind sinnlos. |

**Zusatzregel:** Melden zwei Laufwerke direkt nacheinander exakt gleich viele freie Bytes, gelten sie als dieselbe Platte. Das trifft
Freigaben eines NAS und Datasets eines ZFS-Pools. Der Irrtum in der Gegenrichtung (zwei fabrikneue, gleich große Platten) ist harmlos: Der
Platz wird für einen Stapel zu vorsichtig geplant.

**Umbenennen bleibt an den Einhängepunkt gebunden.** Zwei Bind-Mounts derselben Platte haben eine gemeinsame `Id`, Umbenennen dazwischen
scheitert trotzdem. `IsSameVolume` vergleicht deshalb weiter Einhängepunkte, nur die Konten nutzen `Id`. Bei einer Kopie innerhalb derselben
Platte wird der volle Bedarf angesetzt, obwohl die Quelle danach verschwindet. Das ist vorsichtig und bewusst so einfach.

**Freier Speicher ist keine Zusage.** Beim Ausprobieren meldete `AvailableFreeSpace` 1,6 GB, das Schreiben von 30 MB scheiterte an einem
Kontingent. „Platte voll“ mitten im Kopieren bleibt also ein normaler Fall: Teildatei weg, Quelle unberührt, Eintrag gestrichen. Das leistet
`FileTransfer` heute schon.

**Verknüpfungen (Symlinks) werden dabei nicht aufgelöst.** Zeigt ein Ordner der Freigabe per Symlink auf eine andere Platte, zählt er zum
Laufwerk, auf dem der Link liegt. Verschieben kopiert dann wie vor V1 direkt unter dem Zielnamen. Platten also einhängen, nicht verlinken.

### 6.2 Verschieben zwischen Platten

Der Ablauf in `FileTransfer` und der Tausch beim Ersetzen bleiben. Zu ergänzen ist:

| Thema | Lösung |
|---|---|
| **Rückgängig** (B5) | `OperationHistory` nutzt `FileTransfer` statt `FileOperations.MoveFile`. Vorher prüft es den Platz auf der alten Platte. Fortschritt nach Bytes, Abbruch mitten in der Datei möglich. |
| **Papierkorb** (B6) | Er liegt im obersten Ordner der Freigabe, der noch auf **demselben Einhängepunkt** wie die Datei ist. `GetContents`, `Purge` und `Empty` sehen in allen diesen Ordnern nach. Bestehende Papierkörbe gelten weiter. |
| **Absturz nach der Kopie** (B7) | Ist ein `MoveFile`-Schritt noch `Pending` und liegen beide Dateien gleich groß da, geht beim Zurücknehmen die Kopie in den Papierkorb |
| **Teildateien** (B7) | Nach einem Absturz darf nur `NewPath + ".mediataqqer-teil"` eines `Pending`-Schritts weg, und nur, wenn die Quelle noch da ist und **nicht selbst** diese Datei ist. Brach das Zurücknehmen ab, gilt dasselbe in Gegenrichtung für `OldPath`. Steht die Datei selbst als Ziel im Verlauf und wurde nicht weiterverschoben, bleibt sie immer. Neue Kopien überschreiben nie einen belegten Zwischennamen. Siehe Warnung. |
| **Rechte** (B8) | `KeepAttributes` aus `LibraryRemuxer` zieht nach Core um und gilt auch für Kopien. Besitzer und Gruppe bestimmt das Zielsystem. |
| **Prüfung der Kopie** | Größe und `Flush(flushToDisk: true)` wie bisher. Eine Prüfsumme läse jede Datei noch einmal (S7). |

> **Warnung zu Teildateien:** Beim Ersetzen heißt auch die **fertige** neue Datei vorübergehend `*.mediataqqer-teil`, und ihre Quelle ist
> dann schon gelöscht. Ein Aufräumen nach Dateiendung würde die einzige Kopie vernichten. Dieser Fall braucht einen eigenen Test.

### 6.3 Docker

Bindet Docker einen Ordner ein, bevor die Platte des Hosts eingehängt ist, sieht der Container den leeren Ordner der Systemplatte. Das ist
genau der Fall „plötzlich leer“ aus 3.6. `docs/HOSTING.md` erhält deshalb ein Beispiel:

```yaml
    volumes:
      - ./data:/data
      - /mnt/platte1:/media/platte1
      - /mnt/platte2:/media/platte2
```

Dazu drei Hinweise: Jede Platte als eigene Freigabe eintragen (`/media/platte1`, `/media/platte2`). Der Eingang gehört auf eine der
Medienplatten, dann ist ein Teil der Übertragungen nur ein Umbenennen. Der Containerstart muss auf die Laufwerke warten.

## 7. Oberfläche

### 7.1 Einstellungen

`ImportSettingsEditor` gruppiert die Zielordner nach Art, später nach Kategorie:

```
Serien                         Neue Titel: [Meister freier Speicher ▾]
  ↑↓  Platte1:/serien    1,2 von 3,6 TB frei                        🗑
  ↑↓  Platte2:/serien    0,4 von 7,3 TB frei                        🗑
  ↑↓  Platte3:/serien    dieselbe Platte wie Filme › Platte3        🗑
  + Zielordner hinzufügen
Mindestens frei lassen: [20] GB  und  [0] %
Neue Titel lassen diesen Platz frei. Neue Folgen vorhandener Serien dürfen ihn nutzen.
```

- Die Strategie erscheint erst ab zwei Ordnern. Die Pfeile sind nur bei „Der Reihe nach“ wichtig und dort erklärt.
- Speicherwerte lädt die Seite nach, eine hängende Netzfreigabe darf sie nicht aufhalten.
- Ist Jellyfin verbunden und kennt den neuen Ordner nicht, steht das direkt am Ordner. Bisher zeigt es erst der Abgleich
  (`JellyfinFindingKind.UnknownFolder`).

### 7.2 Eingang

- **Je Zeile** unter dem Zielpfad eine kurze Begründung. Den Platz zeigt sie nur, wenn er knapp ist.

| Fall | Text |
|---|---|
| Vorhandene Serie | „Zur vorhandenen Serie auf Platte1“ |
| Verteilte Serie | „Staffel 3 liegt auf Platte2“ |
| Neu | „Neu auf Platte2, dort ist am meisten frei (1,2 TB)“ |
| Von Hand | „Von dir gewählt“ |

- **Über der Tabelle** je beteiligter Platte ein Balken für die aktuelle Auswahl: „Platte2: 1,2 TB frei, danach 0,9 TB“. Passt es nicht, ist
  er rot und nennt den Fehlbetrag. Bei nur einem Ziel ohne Engpass entfällt die Leiste.
- **Je Titel übersteuern:** `AssignTitleDialog` zeigt bei jedem Zielordner den freien Platz. Neu ist „Andere Platte“ auch für **vorhandene
  Serien**, mit dem Hinweis, dass die Serie danach auf zwei Platten liegt. Für Filme gibt es das nicht.
- **Für den Stapel übersteuern:** „Neue Titel nach …“ setzt das Ziel aller markierten **neuen** Titel. Vorhandene bleiben unberührt.

Das automatische Einsortieren (`InboxSession.ExecuteSureAsync`) braucht keine eigene Regel. Alles, was eine Entscheidung verlangt, hat
mindestens Stufe „Prüfen“ und wartet.

### 7.3 Systemprüfung

`SystemCheck` erhält eine Gruppe „Zielordner“ mit denselben Zeitlimits wie bei den Freigaben:

| Prüfung | Stufe |
|---|---|
| Zielordner nicht erreichbar oder plötzlich leer | Fehler |
| Zielordner nicht beschreibbar | Warnung |
| Auf keiner Platte einer Kategorie ist die Reserve noch frei | Warnung: „Für neue Serien ist kein Platz mehr.“ |
| Einzelne Platte unter der Reserve | Info, denn die Verteilung weicht aus |
| Zwei Zielordner einer Kategorie auf derselben Platte | Info |
| Eine Freigabe umfasst mehrere Laufwerke | Info mit Verweis auf 6.3 |

## 8. Meilensteine

Größe wie in Plan 01: S = ein kleiner PR, M = ein größerer, L = mehrere PRs. Jeder Meilenstein ist einzeln nutzbar.

### V1 – Sicher über mehrere Platten ✅

Behebt B2 bis B9, ohne die Zielwahl für Neues zu ändern. Einzige Ausnahme: Fehlt der erste Zielordner, ist der erste erreichbare das Ziel.

| Paket | Inhalt | Größe | Stand |
|---|---|---|---|
| 1.1 | `Volume` und `DiskSpace`: gemeinsamer Speicher, UNC-Pfade, Zeitlimit (B9) | M | umgesetzt |
| 1.2 | Papierkorb auf demselben Einhängepunkt (B6) | M | umgesetzt |
| 1.3 | Rückgängig über `FileTransfer`, unterbrochene Verschiebungen, Teildateien, Rechte (B5, B7, B8) | M | umgesetzt |
| 1.4 | Eingang: leere und fehlende Zielordner nach 3.6 (B2, B4), vorhandene Folgen auf allen Platten (B3) | M | umgesetzt |

**Abnahme:** Ein nicht eingehängtes Laufwerk führt nie zu einem neuen Titelordner. Eine Folge, die auf Platte 2 liegt, wird erkannt, auch
wenn das Ziel Platte 1 wäre. Nach einem Absturz an jeder Stelle einer Verschiebung bleibt mindestens eine vollständige Datei, und der
Verlauf stellt den Ausgangszustand wieder her.

**Offen nach V1:**

- Die Messung auf dem Zielserver steht aus. Unter Linux ist der Ablauf zwischen zwei echten Dateisystemen getestet, NFS, SMB und Windows sind
  es nicht. Den Windows-Teil prüft erst die CI.
- Der Ordner-Packer (`FolderPackerService`) verschiebt weiter mit `FileOperations.MoveFile`, über Laufwerke also ohne Zwischennamen. Er
  gehört auf `FileTransfer` umgestellt.

### V2 – Verteilen ✅

| Paket | Inhalt | Größe | Stand |
|---|---|---|---|
| 2.1 | `PlacementPlanner` und `SpaceBudget` in Core mit Tabellentests | M | umgesetzt |
| 2.2 | `ImportPlanner` plant je Titel und Stapel, verteilte Serien nach 3.2 | L | umgesetzt |
| 2.3 | `ImportExecutor`: Prüfung vor jeder Datei, Ergebnis je Datei statt Abbruch, Schutz vor doppelten Titelordnern | M | umgesetzt |
| 2.4 | `PlacementSettings` mit Prüfung, einfache Auswahl in den Einstellungen, Begründung im Eingang | M | umgesetzt |

**Abnahme:** Das Beispiel aus 3.3 ergibt für jede Strategie die Tabelle. Neue Folgen landen auch dann bei ihrer Serie, wenn eine andere
Platte mehr Platz hat. Kein Stapel wird vorausgewählt, der nicht passt. Mit nur einem Zielordner je Art ändert sich nichts.

**Abweichungen vom Entwurf:**

- Die Reserve gilt nur für Kategorien mit mindestens zwei Ordnern, ebenso Begründung und Rückfrage. Mit einem Ordner bleibt es bei der
  Untergrenze von 200 MB, sonst hätte sich dort doch etwas geändert.
- Die Strategie steht direkt an der Kategorie (`LibraryCategory.Strategy`), weil Plan 02 schon umgesetzt war. `StorageCategory` und
  `StorageCategories.For` entfallen. `Placement` enthält nur `ReserveGigabytes` und `ReservePercent`.
- Das Ergebnis des Planers heißt `PlacementDecision`, `Placement` ist der Namensraum. `PlacementRequest` kennt je Datei Größe und
  Laufwerk sowie die Wahl von Hand.
- Wählt jemand den Ordner selbst, darf der Titel die Reserve nutzen, die Untergrenze gilt weiter.

**Offen nach V2:**

- Ist die Platte einer vorhandenen Serie voll, nennt der Eingang den Fehlbetrag und den Papierkorb. Das Ausweichen von Hand (3.5) und der
  Umzug der ganzen Serie (S2/S9) fehlen noch.
- Die Abrechnung folgt nicht den Haken (3.5, Paket 3.1). Wer trotz Warnung alles auswählt, bekommt den Fehler je Datei beim Einsortieren.
- Auf echten Platten und Netzfreigaben ist die Verteilung nicht erprobt, die Tests nutzen nachgestellte Laufwerke (`FakeDisks`).

### V3 – Bedienung (umgesetzt)

| Paket | Inhalt | Größe |
|---|---|---|
| 3.1 | Speicherleiste im Eingang (`SpaceSummary`), rechnet live mit der Auswahl | M |
| 3.2 | Übersteuern je Titel (auch vorhandene Serien mit Warnung) und für den Stapel („Neue Titel nach …“), sowie kompletter Serien-Umzug (`TitleMover`) bei voller Platte (S2/S9) | M |
| 3.3 | Einstellungen (`CategoryDialog`): freier Speicher und Hinweis auf geteilte Platten asynchron geladen | M |
| 3.4 | Systemprüfung (`SystemCheck`): Reserve-Warnungen und Hinweis auf geteilte Platten | S |

**Abnahme:** Zu jedem Ziel ist ohne Klick sichtbar, warum es gewählt wurde. Eine hängende Netzfreigabe blockiert weder Eingang noch
Einstellungen.

```mermaid
flowchart LR
    V1["V1 Sicher über mehrere Platten"] --> V2["V2 Verteilen"]
    P2["Plan 02 Kategorien"] -. "günstiger vorher" .-> V2
    V2 --> V3["V3 Bedienung"]
```

## 9. Tests und Risiken

### 9.1 Testplan

`DiskSpace` wird wie bisher durch Ableiten ersetzt. Aus den vier kleinen Nachbauten entsteht **ein** gemeinsamer `FakeDisks` in
`tests/Shared/`: Einhängepunkte mit eigener `Id`, Größe und freiem Platz, der beim Kopieren auf Wunsch abnimmt. `ImportFixture` erhält
beliebig viele Platten statt des Schalters `HasSeparateLibrary`.

| Ebene | Fälle |
|---|---|
| **Core: `PlacementPlanner`** | Jede Strategie mit der Tabelle aus 3.3; Gleichstand; Titel passt nirgends; passt nur allein; Reserve in GB und Prozent; zwei Ordner mit gleicher `Id`; Platz unbekannt; Hardlink; gleiche Eingabe in anderer Reihenfolge ergibt dasselbe |
| **Core: `DiskSpace`** | `mountinfo` als Text: Bind-Mount, NFS, SMB, Leerzeichen im Pfad (`\040`), ineinander liegende Einhängepunkte; gleicher freier Platz bei verschiedenen Nummern |
| **Core: `FileTransfer`, `RecycleBin`** | Rechte und Zeit nach der Kopie; „Platte voll“ mitten in der Datei; Papierkorb auf dem Einhängepunkt der Datei; Leeren findet alle Papierkörbe |
| **Library: `ImportPlanner`** | Neue Folge auf Platte 2; Staffel auf einer, beiden und keiner Platte; loser Film; Platte fehlt, ist leer oder antwortet nicht, jeweils mit und ohne Eintrag im Verzeichnis; Reserve nur für Neues; Untertitel zählen mit |
| **Library: `ImportExecutor`** | Eine Platte voll, die andere nicht; Platz schwindet während des Stapels; Titelordner entsteht zwischenzeitlich auf anderer Platte; Ersetzen und Zurücknehmen über zwei Platten |
| **Library: `OperationHistory`** | Zurücknehmen über Platten samt Abbruch; Neustart vor, während und nach der Kopie; **geparkte fertige Datei wird nie als Rest gelöscht** |
| **Library: `SystemCheck`, Einstellungen** | Jede Zeile aus 7.3; alte `settings.json` ohne `Placement`; ineinander liegende Zielordner |
| **Web: bUnit** | Begründung je Zeile; Leiste folgt den Haken; Knopf aus bei Überbuchung; „Neue Titel nach …“ lässt Vorhandenes unberührt; Strategie erst ab zwei Ordnern |
| **Echte Dateisysteme** | Unter Linux zwischen Temp-Ordner und `/dev/shm` verschieben und zurücknehmen, übersprungen, wenn beide gleich sind. Unter Windows freier Platz über UNC (`\\localhost\C$`), übersprungen ohne Zugriff. |

`FullDisk_ChangesNothing` erwartet heute eine `IOException` und wird auf das Ergebnis je Datei umgestellt. Die Zusage „nichts geändert“
bleibt.

### 9.2 Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Nicht eingehängte Platte wird beschrieben | V1 vor V2, leere Ordner nach 3.6, Hinweis in `HOSTING.md` |
| Serie zerfällt auf mehrere Platten | Entscheidung je Titel, Ausweichen nur von Hand, Prüfung vor dem Anlegen |
| Jellyfin zeigt eine verteilte Serie doppelt | Vermutlich gibt es dafür eine Bibliotheksoption zum Zusammenführen. **Nicht geprüft**, vor 3.2 am laufenden Server testen. |
| Freier Platz stimmt nicht (Kontingent, Pool, Netz) | Reserve, erneute Prüfung vor jeder Datei, sauberer Abbruch |
| Aufräumen löscht die einzige Kopie | Strenge Bedingung in 6.2 mit eigenem Test |
| Verhalten ändert sich nach dem Update unbemerkt | Changelog, Begründung in jeder Zeile |
| Plan 02 wählt ein anderes Modell | Nur `StorageCategories.For` und der Ort der Strategie hängen davon ab |

**Nicht geprüft:** Das Verhalten unter Windows und auf echten NFS- oder SMB-Freigaben sowie die Gerätenummern von Btrfs-Subvolumes sind aus
Kenntnis der Schnittstellen beschrieben, nicht gemessen. Paket 1.1 beginnt deshalb mit einer Messung auf dem Zielserver.

## 10. Entscheidungen

> **Entschieden am 28.12.2026:** Ist die Platte einer vorhandenen Serie voll, wird **nachgefragt** und zusätzlich der **komplette Umzug** der gesamten Serie auf eine Platte mit genügend freiem Speicher angeboten (S2/S9).

| Nr. | Frage | Möglichkeiten | Entscheidung / Empfehlung |
|---|---|---|---|
| **S1** | Vorgabe für neue Titel | Meister freier Speicher / höchster Anteil / der Reihe nach / nachfragen | Empfehlung: **Meister freier Speicher** |
| **S2** | Platte einer vorhandenen Serie ist voll | Sperren und nachfragen / von selbst ausweichen | **Entschieden:** **Nachfragen und kompletten Umzug anbieten.** Die Serie bleibt zusammen; es wird angeboten, den bestehenden Serienordner samt neuen Folgen auf eine Platte mit genügend Platz zu verschieben. |
| **S3** | Verteilte Serie, neue Staffel | Platte der neuesten Staffel / meiste Folgen / meister freier Speicher | Empfehlung: **Neueste Staffel**, mit Bestätigung |
| **S4** | Höhe der Reserve | 10 / 20 / 50 GB, dazu Prozent | Empfehlung: **20 GB und 0 %** (bei 4K/Remux eher 50 GB) |
| **S5** | Dürfen neue Folgen die Reserve aufbrauchen? | Ja, bis 200 MB / nein | Empfehlung: **Ja**, mit Hinweis |
| **S6** | Eine Platte fehlt, der Titel ist unbekannt | Immer sperren / bestätigen lassen, wenn die Platte schon eingelesen war | Mit V1 wie empfohlen umgesetzt: **Bestätigen lassen**, das automatische Einsortieren wartet dann |
| **S7** | Kopien zusätzlich per Prüfsumme vergleichen? | Nein / einstellbar / immer | Empfehlung: **Nein** |
| **S8** | Reihenfolge der Pläne | Erst 02, dann 03 / erst 03 / verschränkt | Empfehlung: **Verschränkt:** V1 sofort, dann Plan 02, dann V2 und V3 |
| **S9** | Serie oder Film auf eine andere Platte umziehen | Hier aufnehmen / eigener Plan / gar nicht | **Entschieden:** Mit S2 verknüpft – **kompletter Umzug einer Serie** wird als Option angeboten, wenn ihre Platte voll ist (baut auf V1 und `FileTransfer`/`OperationHistory` auf). |

Für die Umsetzung hilfreich, aber keine Voraussetzung: Wie sind die Platten eingebunden, also einzeln, als NAS-Freigaben oder als Verbund?
Davon hängt ab, welche Zeile aus 6.1 zuerst zu messen ist.
