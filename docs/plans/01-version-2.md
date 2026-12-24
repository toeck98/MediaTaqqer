# Plan 01 – MediaTaqqer 2: vom Umbenenner zur Medienwerkstatt

> **Status:** Entwurf vom 24.12.2026, noch nichts umgesetzt. Offene Entscheidungen stehen in [Abschnitt 9](#9-offene-entscheidungen).
> Vorbilder: ComicBäqqer (Architektur, Bedienung) und Sonarr/Radarr/Bazarr (Import, Benennung, Qualitätsregeln).

## 1. Zielbild

Heute ist MediaTaqqer eine Sammlung einzelner Werkzeuge: Ordner wählen, Liste laden, ausrichten, umbenennen, dann dasselbe
auf der nächsten Seite für MKV-Spuren, Metadaten und Ordner. Jede Seite beginnt bei null.

Version 2 kennt die Medien statt nur die Dateien:

1. **Eingang:** Neue Dateien werden erkannt, einer Serie oder einem Film zugeordnet, geprüft und in einem Schritt einsortiert.
2. **Bibliothek:** Der Bestand ist durchsuchbar. Fehlende Folgen, Dubletten und Regelverstöße sind auf einen Blick sichtbar.
3. **Aufträge und Verlauf:** Alles Längere läuft im Hintergrund weiter, auch bei geschlossenem Browser, und lässt sich später
   zurücknehmen.

**Leitregel:** Lieber nachfragen als falsch umbenennen. Unsichere Zuordnungen werden nie automatisch ausgeführt.

### Nicht-Ziele

- Kein Suchen oder Herunterladen: keine Indexer, Download-Clients, Wunschlisten oder RSS. Dafür gibt es Sonarr und Radarr.
- Kein Medienserver und keine Wiedergabe. Das macht Jellyfin.
- Kein Transkodieren. Remux (Spuren entfernen, verlustfrei) ja, Neukodierung nein.

## 2. Befund im heutigen Stand (v1.3.0 plus PR #18 und #19)

### 2.1 Fehler

| Nr. | Befund | Folge | Nachweis |
|---|---|---|---|
| **F1** | Dateien und Folgen werden über die **Listenposition** gepaart. „Automatisch ausrichten“ lässt fehlende Folgen aus, statt eine Lücke zu halten. | Ohne Folge 3 wird `S01E04` zu `S01E03 Titel3`, Status „Ok“. | Mit Test nachgestellt |
| **F2** | Die Staffel der Datei wird beim Ausrichten nicht geprüft. | `S02E01` wird zu `S01E01`, Status „Ok“. | Mit Test nachgestellt |
| **F3** | Eine Doppelfolge belegt nur einen Listenplatz, wenn die Folgen in der Liste getrennt stehen. | Alle folgenden Dateien verrutschen um eins. | Mit Test nachgestellt |
| **F4** | Der Zielkonflikt wird gegen den Ist-Zustand geprüft, nicht gegen den Zustand nach dem Stapel. | Verschieben um eins (`E01`→`E02`, `E02`→`E03`) wird als Konflikt blockiert. | Code (`GeneratePreview`) |
| **F5** | `TMDbService` und `FileService` verschlucken Ausnahmen. | Falscher API-Schlüssel, Netzfehler und fehlende Rechte sehen aus wie „nichts gefunden“. | Code |
| **F6** | Compliance: externe Untertitel (`.ger.forced.srt`) zählen nicht, mehrere Standard-Tonspuren fallen nicht auf, Sprachvarianten kennt der Vergleich nur für Deutsch und Englisch (`fre`/`fra` gilt als ungleich). | Falsche Verstöße, übersehene Verstöße. | Code |
| **F7** | MKV-Scan und Auto-Fix haben in der Oberfläche kein Abbrechen, der Auto-Fix kein Rückgängig. | Widerspricht `AGENTS.md` 2.2. | Code |

### 2.2 Strukturelle Grenzen

| Nr. | Grenze | Auswirkung |
|---|---|---|
| **G1** | Vorgänge hängen an der geöffneten Seite, `UndoService` lebt pro Verbindung. | Tab geschlossen: Vorgang stoppt, Rückgängig ist weg. |
| **G2** | Kein Bestand, keine Datenbank. | Jeder Scan beginnt neu, keine Aussage über fehlende Folgen oder Dubletten. |
| **G3** | Der Ordnerdialog zeigt das gesamte Dateisystem, es gibt keine Freigaben und keine Anmeldung. | Für lokalen Betrieb in Ordnung, für Serverbetrieb nicht. |
| **G4** | Filme laufen als Sonderfall der Serienseite: ein Titel für alle Dateien, kein Filmordner beim Umbenennen. | Mehrere Filme auf einmal gehen nicht. |
| **G5** | Der Namensparser erkennt nur `S01E02` und `1x02`. Jahr, Auflösung, Quelle und Gruppe gehen verloren. | Absolute Nummern (`E1071`, `- 012`), Datumsfolgen und „Staffel 1 Folge 3“ bleiben unerkannt; das Jahr landet im Titel. |
| **G6** | Keine Anbieter-ID im Namen (`[tmdbid-…]`). | Jellyfin muss Titel raten. |
| **G7** | Logik steckt in großen Razor-Seiten (`SeriesRename.razor` 803 Zeilen, `FolderPacker.razor` 645). | Bedienlogik ist kaum testbar. |

## 3. Was wir übernehmen

### 3.1 Aus ComicBäqqer

| Baustein | Nutzen hier | Übernahme |
|---|---|---|
| `FileAccessPolicy`, `FileLocation`, `PathLockProvider`, `SafeFileOperations` | Freigaben, Pfadsperren, sichere Dateioperationen (G3) | Fast unverändert, nur an `Core.Results` gekoppelt |
| `AppDatabase` mit Schema je Komponente (SQLite) | Bestand, Verlauf, Cache (G2) | Fast unverändert |
| `JobService` mit zwei Spuren und Status „Benutzeraktion nötig“ | Hintergrundaufträge (G1) | Konzept und Verträge; der Dienst selbst hängt an Comic-Fachlogik und wird entkoppelt |
| `ChangeLog` | Dauerhafter Verlauf mit Rückgängig | Nur das Konzept, das Datenmodell ist zu comicspezifisch |
| `Tagging/Updates` (Backup, Update, Rollback) | Erledigt Phase 6 aus `PLAN.md` | Kern unverändert, Backup und Installation an unsere Einstellungen anpassen |
| Explorer-Oberfläche, Mehrfachauswahl, Prüfdialog, Lückenreport, Qualitätsübersicht | Bedienkonzept | Muster, keine Kopie |
| Zentrale Paketversionen, Warnungen als Fehler, bUnit-Tests | Codequalität (G7) | Direkt |

**Kopieren statt gemeinsames Paket:** Die Bausteine werden mit angepasstem Namespace kopiert und die Herkunft vermerkt. Ein
gemeinsames NuGet-Paket lohnt sich erst, wenn beide Projekte dieselben Teile länger unverändert nutzen.

### 3.2 Aus den *arr-Programmen

| Funktion | Vorbild | Entscheidung | Meilenstein |
|---|---|---|---|
| Interaktiver Import mit Begründung, warum etwas nicht passt | Sonarr/Radarr „Manual Import“ | Kernfunktion | M3 |
| Bestandsimport einer vorhandenen Bibliothek | „Library Import“ | Ja | M2 |
| Namensvorlagen für Ordner und Datei, mit IDs und Medieninfos | „Media Management“ | Ja | M3 |
| Fehlende Folgen | „Wanted“ | Ja, als Anzeige ohne Suche | M2 |
| Qualitätsprofil und Upgrade-Regel | „Quality Profiles“ | Vereinfacht: Rangliste statt Punktesystem | M4 |
| Custom Formats mit Punkten | „Custom Formats“ | Nein, für manuellen Betrieb zu aufwendig | – |
| Papierkorb mit Aufbewahrung, Prüfung auf freien Speicher | „File Management“ | Ja, von Anfang an | M1 |
| Verlauf pro Datei | „History“ | Ja | M1 |
| Systemprüfung | „System → Status“ | Ja | M1 |
| Hardlink oder Kopie statt Verschieben | „Importing“ | Ja, einstellbar | M3 |
| NFO-Dateien und Bilder | „Metadata“ | Optional | M5 |
| Benachrichtigungen | „Connect“ | Jellyfin-Aktualisierung und ein allgemeiner Webhook | M5 |
| Massenbearbeitung und Tags | „Mass Editor“ | Mehrfachauswahl ja, freie Tags erst bei Bedarf | M2 |
| Untertitel-Vollständigkeit | Bazarr | Nur anzeigen, was fehlt; kein Download | M4 |
| Kalender, Indexer, Download-Clients, Import-Listen | alle | Nein, siehe Nicht-Ziele | – |

## 4. Architektur

### 4.1 Projekte

```
src/
  MediaTaqqer.Core/      reine Fachlogik, kein ASP.NET, kein SQLite
    Parsing/  Naming/  Matching/  Compliance/  Quality/  FileSystem/  Results/
  MediaTaqqer.Library/   Datenbank, Online-Quellen, Abläufe
    Data/  Catalog/  Import/  History/  Online/  Jellyfin/  MediaTools/  Updates/
  MediaTaqqer/           Blazor Server: Seiten, Dialoge, JobService, Endpunkte
tests/                   je Projekt ein Testprojekt, Web zusätzlich mit bUnit
```

Abhängigkeit nur in eine Richtung: Web → Library → Core. Das Webprojekt behält seinen Namen, damit Dockerfile, Release-Archive
und `MediaTaqqer.dll` gleich bleiben. Der Umbau verschiebt zuerst nur Dateien; Verhalten ändert sich in eigenen PRs.

### 4.2 Regeln für alle Module

- Dateizugriff nur über `IFileAccessPolicy`. Die Oberfläche zeigt `Freigabe:relativer/Pfad`.
- **Erst planen, dann ausführen:** Jede Änderung entsteht als unveränderlicher Plan (`OperationPlan`), wird angezeigt und genau so
  ausgeführt. Vor jedem Schritt werden Größe und Änderungszeit der Quelle erneut geprüft.
- Jede Datei liefert ein eigenes Ergebnis (`Success`, `NeedsDecision`, `Conflict`, `Skipped`, `Failed`, `Cancelled`).
- Nie überschreiben, nie endgültig löschen: Ersetztes geht in den Papierkorb der jeweiligen Freigabe.
- Über Dateisystemgrenzen hinweg: kopieren, prüfen, umbenennen, erst dann die Quelle entfernen.
- Jeder Schritt steht vor der Ausführung im Verlauf. Nach einem Absturz zeigt der nächste Start unfertige Aufträge.

### 4.3 Datenhaltung

`/data/MediaTaqqer/` enthält `settings.json` (Einstellungen), `mediataqqer.db` (SQLite, WAL) und `cache.db` (Online-Antworten,
jederzeit löschbar). **Die Dateien auf der Platte bleiben die Wahrheit**, der Bestand lässt sich jederzeit neu aufbauen.

| Tabelle | Inhalt |
|---|---|
| `titles` | Serie oder Film: Art, Titel, Originaltitel, Jahr, Originalsprache, TMDb-/IMDb-/TVDB-ID, Ordner, Profil, Episodenreihenfolge |
| `episodes` | Staffel, Folge, absolute Nummer, Titel, Datum |
| `files` | Freigabe, Pfad, Größe, Änderungszeit, erkannte Qualität, Release-Gruppe, Versionsbezeichnung |
| `file_episodes` | Zuordnung Datei zu Folge(n); trägt Doppelfolgen und mehrere Versionen |
| `tracks` | Spuren aus `mkvmerge -J` und externe Untertitel: Art, Codec, Sprache, Flags, Kanäle, HDR |
| `violations` | Regelverstöße je Datei |
| `import_items` | Eingang: Datei, Vorschlag, Sicherheit, Begründung, Status |
| `operations`, `operation_steps` | Aufträge und Verlauf: alter und neuer Wert je Schritt, rücknehmbar |

Der Index ist über Pfad, Größe und Änderungszeit geschlüsselt; unveränderte Dateien werden nicht erneut gelesen.

### 4.4 Zuordnung mit Sicherheitsstufe

Ersetzt die Paarung über die Listenposition (F1 bis F3). Eine Zuordnung ist ein eigenes Objekt: Datei → Titel → Folge(n).

| Stufe | Beispiel | Verhalten |
|---|---|---|
| **Sicher** | Staffel und Folge erkannt, Folge existiert, Titel über ID oder gemerkten Ordner bekannt | Vorausgewählt |
| **Prüfen** | Titel nur ähnlich, Jahr weicht ab, absolute Nummer umgerechnet, Laufzeit weicht stark ab | Sichtbar, muss bestätigt werden |
| **Offen** | Keine Nummer erkannt oder Folge existiert nicht | Nicht ausführbar, manuelle Auswahl |

Jede Stufe nennt ihre Gründe im Klartext. Manuelle Entscheidungen werden je Ordner und Serienname gemerkt.

## 5. Oberfläche

| Bereich | Inhalt |
|---|---|
| **Übersicht** | Eingang (n neu, n zu prüfen), laufende Aufträge, Bestandsprobleme, freier Speicher |
| **Eingang** | Tabelle: Datei → erkannter Titel und Folge → Zielname → Qualität → Hinweis; Mehrfachauswahl, „Einsortieren“ |
| **Bibliothek** | Filme und Serien als Poster oder Liste; Filter „fehlende Folgen“, „Regelverstoß“, „Dublette“, „ohne ID“; Titelseite mit Staffeln, Dateien, Spuren, Verlauf |
| **Explorer** | Freigaben-Baum für alles, was kein Titel ist; Umbenennen, Packen, Metadaten auf Auswahl |
| **Aufträge und Verlauf** | Fortschritt, Ergebnis je Datei, Abbrechen, Fehlgeschlagene wiederholen, Rückgängig |
| **Werkzeuge** | MKV-Editor, Episodenliste (wunschliste.de), Metadaten, GoPro |
| **Einstellungen** | Freigaben, Benennung mit Live-Vorschau, Profile, TMDb, Jellyfin, System |

Bestehende Werkzeuge bleiben über die ganze Umbauzeit nutzbar und werden erst entfernt, wenn der Ersatz ihre Fälle abdeckt.

## 6. Meilensteine

Jeder Meilenstein ist einzeln nutzbar und wird als Release veröffentlicht. Größe: S = ein kleiner PR, M = ein größerer, L = mehrere PRs.

### M0 – Richtig umbenennen (v1.4.0)

Behebt Fehler, die heute falsche Dateinamen erzeugen. Unabhängig von allem Weiteren und **zuerst umzusetzen**.

| Paket | Inhalt | Größe |
|---|---|---|
| 0.1 | Ausdrückliche Zuordnung Datei → Folge statt Listenposition; fehlende Folge als eigene Zeile, Staffelprüfung, Doppelfolgen (F1–F3) | M |
| 0.2 | Stapel in zwei Phasen über Zwischennamen; Konfliktprüfung gegen den Endzustand; bei Fehler Rückkehr zum Ausgangsnamen (F4) | M |
| 0.3 | Fehler aus TMDb und Verzeichnisscan anzeigen, Schlüsseltest in den Einstellungen (F5) | S |
| 0.4 | Compliance: externe Untertitel, mehrere Standardspuren, vollständige ISO-639-Zuordnung, Abbrechen (F6, F7) | M |
| 0.5 | CI baut das Docker-Image und ruft Startseite und `blazor.web.js` ab | S |

**Abnahme:** Für die drei nachgestellten Fälle aus 2.1 gibt es Tests, die heute fehlschlagen und danach bestehen. Keine Datei ohne
erkannte Folge kann ausgeführt werden. Verschieben um eins funktioniert.

### M1 – Fundament (v2.0.0)

| Paket | Inhalt | Größe |
|---|---|---|
| 1.1 | .NET 11, zentrale Paketversionen, Warnungen als Fehler (eigener PR, wie bei ComicBäqqer) | S |
| 1.2 | Aufteilung in Core, Library und Web, ohne Verhaltensänderung | M |
| 1.3 | Freigaben: `FileAccessPolicy`, Ordnerdialog zeigt nur noch Freigaben | M |
| 1.4 | `AppDatabase`, Verlauf mit dauerhaftem Rückgängig, auch für MKV-Flags | L |
| 1.5 | `JobService`, bestehende Vorgänge laufen als Auftrag; Auftragsleiste | L |
| 1.6 | Papierkorb mit Aufbewahrung, Speicherprüfung vor dem Start | M |
| 1.7 | Optionale Anmeldung, `/health`, Systemprüfung (Werkzeuge, Rechte, Speicher, TMDb) | M |

**Bruch:** Ohne eingerichtete Freigabe gibt es keinen Dateizugriff. Beim ersten Start schlägt ein Assistent die zuletzt benutzten
Ordner vor; im Container ist `/media` vorbelegt. Daher Version 2.0.0.

**Abnahme:** Browser während eines Auftrags schließen, neu öffnen: Der Auftrag läuft weiter. Nach einem Neustart lässt sich eine
Umbenennung vom Vortag zurücknehmen. Pfade außerhalb der Freigaben sind auch über Symlinks nicht erreichbar.

### M2 – Bibliothek (v2.1.0)

| Paket | Inhalt | Größe |
|---|---|---|
| 2.1 | Index: Scan mit Fortschritt, Spuren über `mkvmerge -J`, nur geänderte Dateien neu lesen | L |
| 2.2 | TMDb-Quelle mit Cache, Begrenzung der Anfragen und klaren Fehlern | M |
| 2.3 | Bestandsimport: Ordner zu Titeln zuordnen, vorhandene IDs und NFO-Dateien auswerten | L |
| 2.4 | Bibliotheksansicht, Titelseite, Filter, Mehrfachauswahl | L |
| 2.5 | Berichte: fehlende Folgen, Dubletten (gleiche Folge, mehrere Dateien), Titel ohne ID | M |

**Abnahme:** Ein zweiter Scan ohne Änderungen liest keine Mediendatei erneut. Eine Staffel mit Lücke zeigt genau die fehlenden,
bereits ausgestrahlten Folgen. Der Bestand lässt sich löschen und verlustfrei neu aufbauen.

### M3 – Eingang (v2.2.0)

| Paket | Inhalt | Größe |
|---|---|---|
| 3.1 | Neuer Release-Parser: Titel, Jahr, Staffel/Folge, absolute Nummer, Datum, Auflösung, Quelle, HDR, Sprache, Gruppe, Fassung; auch Ordnernamen (G5) | L |
| 3.2 | Zuordnung mit Sicherheitsstufe und Begründung (4.4), gemerkte Entscheidungen | L |
| 3.3 | Namensvorlagen für Serien-, Staffel- und Filmordner sowie Dateien; Jellyfin-Vorgaben mit `[tmdbid-…]` und Versionen ` - 1080p` (G6) | M |
| 3.4 | Eingangsseite für Serien **und** mehrere Filme (G4); Beispielvideos und Beifang aussortieren | L |
| 3.5 | Verschieben, Kopieren oder Hardlink; Verhalten bei vorhandener Datei: überspringen, als Version ablegen, ersetzen | M |
| 3.6 | Specials (`Season 00`) und alternative Episodenreihenfolgen (DVD, absolut) über TMDb-Episodengruppen | M |

Standardvorlagen nach Jellyfin-Dokumentation:

```
Filme:  {Titel} ({Jahr}) [tmdbid-{TmdbId}]/{Titel} ({Jahr}) [tmdbid-{TmdbId}]{ - Version}.mkv
Serien: {Serie} ({Jahr}) [tmdbid-{TmdbId}]/Season {Staffel:00}/{Serie} S{Staffel:00}E{Folge:00} {Titel}.mkv
```

**Abnahme:** Ein gemischter Ordner mit Staffelpaket, drei Filmen, Untertiteln und Beispielvideo wird ohne Tippen vorgeschlagen.
Der Parser besteht eine Sammlung von mindestens 200 echten Namensmustern. Unsichere Treffer sind nie vorausgewählt.

### M4 – Qualität und Spuren (v2.3.0)

| Paket | Inhalt | Größe |
|---|---|---|
| 4.1 | Profile ersetzen die Compliance-Presets: Regeln je Titelart oder Titel, zum Beispiel „Deutsch“ oder „Anime: Originalton mit deutschen Untertiteln“ | M |
| 4.2 | Verstöße im Bestand statt nur im Einzelscan, Sammelbehebung als Auftrag | M |
| 4.3 | Sprache unbekannter Spuren setzen, einzeln oder für die ganze Staffel | S |
| 4.4 | Remux über `mkvmerge`: Spuren entfernen und sortieren, externe Untertitel einbetten; Original in den Papierkorb, Ergebnis wird vor dem Tausch geprüft | L |
| 4.5 | Rangliste der Qualität, Empfehlung bei Dubletten; gelöscht wird nur nach Bestätigung | M |

**Abnahme:** Nach einem Remux stimmen Laufzeit und verbleibende Spuren mit dem Plan überein, sonst bleibt das Original. Bestehende
Presets werden übernommen.

### M5 – Jellyfin-Anbindung (v2.4.0)

| Paket | Inhalt | Größe |
|---|---|---|
| 5.1 | Verbindung mit API-Schlüssel und Pfadzuordnung; nach dem Einsortieren nur geänderte Pfade aktualisieren | M |
| 5.2 | Abgleich: Was hat Jellyfin nicht oder falsch erkannt? | M |
| 5.3 | Optional NFO-Dateien und Bilder; vorhandene fremde Dateien bleiben unangetastet | M |
| 5.4 | Allgemeiner Webhook für Ereignisse, nutzbar mit Home Assistant | S |

### M6 – Betrieb und Automatik (v2.5.0)

| Paket | Inhalt | Größe |
|---|---|---|
| 6.1 | Backup, Update und Rollback aus ComicBäqqer (ersetzt Phase 6 in `PLAN.md`) | L |
| 6.2 | Überwachter Eingangsordner; wartet, bis Dateien vollständig sind | M |
| 6.3 | Automatisches Einsortieren nur für „Sicher“, je Freigabe einschaltbar, Standard aus | M |
| 6.4 | Kleine HTTP-Schnittstelle, um einen Ordner zur Prüfung anzumelden | S |

### Abhängigkeiten

```mermaid
flowchart LR
    M0["M0 Umbenennen"] --> M1["M1 Fundament"]
    M1 --> M2["M2 Bibliothek"]
    M2 --> M3["M3 Eingang"]
    M2 --> M4["M4 Spuren"]
    M3 --> M5["M5 Jellyfin"]
    M3 --> M6["M6 Automatik"]
```

M3 kommt nach M2, weil Dubletten- und Versionsentscheidungen den Bestand brauchen. Soll der Eingang früher kommen, lassen sich 3.1
bis 3.4 direkt nach 2.2 umsetzen; vorhandene Zieldateien werden dann nur im Zielordner geprüft. M4 und M3 können parallel laufen.

## 7. Tests

- **Parser und Zuordnung:** Tabellentests aus einer Textdatei mit echten Namensmustern. Jede Fehlzuordnung wird dort ergänzt.
- **Dateioperationen:** echte Temp-Verzeichnisse unter Linux und Windows, dazu Abbruch, volle Platte, gesperrte Datei und
  Absturz zwischen zwei Schritten.
- **MKV:** kleine erzeugte Testdateien mit echten MKVToolNix-Aufrufen in der Linux-CI, sonst `FakeProcessRunner`.
- **Oberfläche:** bUnit für Eingang, Auftragsliste und Dialoge; ein Browsertest je Release.
- **Online:** aufgezeichnete TMDb-Antworten, nie echte Aufrufe in der CI.

## 8. Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Falsche Massenumbenennung | Sicherheitsstufen, unveränderlicher Plan, Verlauf mit Rückgängig, M0 zuerst |
| Umbau dauert, App ist zwischendurch unbrauchbar | Alte Werkzeuge bleiben bis zum Ersatz, jeder Meilenstein ist ein Release |
| Netzlaufwerke: langsam, keine Ereignisse, abweichende Groß-/Kleinschreibung | Index statt Neuscan, Abfrage statt Dateiereignissen, Eigenschaften je Freigabe ermitteln |
| Sonarr oder Radarr verwalten dieselben Ordner | Solche Freigaben schreibgeschützt einbinden |
| Hardlinks: MKV-Änderungen verändern auch die Quelldatei | Vor Änderungen auf Mehrfachverweise prüfen und erst kopieren |
| wunschliste.de ändert die Seite | Bleibt optionale Zusatzquelle, TMDb ist Hauptquelle |
| Funktionsumfang wächst ins Uferlose | Nicht-Ziele in Abschnitt 1, neue Ideen erst in `docs/IDEAS.md` |

## 9. Offene Entscheidungen

| Nr. | Frage | Annahme, falls nichts anderes entschieden wird | Betrifft |
|---|---|---|---|
| E1 | Wo läuft MediaTaqqer, und wie erreicht es die Medien? | Docker auf dem Server, Medien als eingebundenes Netzlaufwerk | M1, M3 |
| E2 | Laufen Sonarr oder Radarr auf derselben Bibliothek? | Nein, MediaTaqqer ist allein zuständig | M3, M6 |
| E3 | Wie kommen Dateien an, und müssen die Originale liegen bleiben? | Ein Eingangsordner, Dateien werden verschoben | M3 |
| E4 | Welche Spuren sollen bleiben? | Deutsch und Originalsprache behalten, nichts automatisch entfernen | M4 |
| E5 | Gibt es Anime mit absoluter Nummer oder Sendungen nach Datum? | Anime ja, Datum nur erkennen | M3 |
| E6 | Darf die vorhandene Bibliothek umbenannt werden, auch mit `[tmdbid-…]`? | Nur neue Titel; Bestand auf Wunsch je Titel | M2, M3 |
| E7 | Wird eine Anmeldung gebraucht? | Ein lokales Passwort, abschaltbar; Zugriff nur im Heimnetz | M1 |
| E8 | Was ist wichtiger: Eingang oder Bibliothek? | Bibliothek zuerst (M2 vor M3) | Reihenfolge |
