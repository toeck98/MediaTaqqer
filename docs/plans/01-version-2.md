# Plan 01 – MediaTaqqer 2: vom Umbenenner zur Medienwerkstatt

> **Status:** Entscheidungen getroffen am 24.12.2026 ([Abschnitt 9](#9-entscheidungen)). M0 (v1.4.0), M1 (v2.0.0), M2 (v2.1.0, ohne Paket 2.9), M3 (v2.2.0), M4 (v2.3.0), M5 (v2.4.0) und M6 (v2.5.0) sind umgesetzt.
> Vorbilder: ComicBäqqer (Architektur, Bedienung) und Sonarr/Radarr/Bazarr (Import, Benennung, Qualitätsregeln). Abschnitt 3.2
> bis 3.4 beruht auf deren gelesenem Quellcode.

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

### 3.2 Aus Sonarr und Radarr

Grundlage: Quellcode vom Dezember 2026, in Auszügen gelesen (Parser, Import, Benennung, Umbenennen, Papierkorb, Systemprüfung).

| Funktion | So machen es die Vorbilder | Entscheidung | Meilenstein |
|---|---|---|---|
| Importprüfung | Viele kleine Regeln, jede liefert eine [Ablehnung mit Grund](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/MediaFiles/EpisodeImport/ImportDecisionMaker.cs) | Kernfunktion, siehe 4.5 | M2 |
| Manueller Import | Jede Zeile hat Serie, Staffel, Folgen, Qualität, Sprache und Gruppe [einzeln änderbar](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/MediaFiles/EpisodeImport/Manual/ManualImportItem.cs), dazu die Gründe | Kernfunktion | M2 |
| Umbenennen im Bestand | Name entsteht aus der [gespeicherten Zuordnung](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/MediaFiles/RenameEpisodeFileService.cs), nie aus der Listenposition; Vorschau zeigt nur Abweichungen | Ja, löst F1 bis F3 dauerhaft | M0, M3 |
| Sicheres Verschieben | [Größe prüfen, bei Fehler zurückrollen](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Common/Disk/DiskTransferService.cs), Groß-/Kleinschreibung über Zwischennamen, auf CIFS kopieren statt verschieben | Ja | M0, M1 |
| Papierkorb | [Aufbewahrung in Tagen](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/MediaFiles/RecycleBinProvider.cs), Zählung ab dem Löschen, Namenskollisionen durchnummeriert | Ja | M1 |
| Namensvorlagen | [Platzhalter mit Längenbegrenzung](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/Organizer/FileNameBuilder.cs), Stile für Doppelfolgen, Ersatz für Doppelpunkte, reservierte Windows-Namen | Ja, mit weniger Platzhaltern | M2 |
| Beispielvideos | [Laufzeit im Verhältnis zur erwarteten Folge](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/MediaFiles/EpisodeImport/DetectSample.cs), nicht Dateigröße oder Name allein | Ja | M2 |
| Extras und Systemordner | [Ausschlussliste](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/MediaFiles/DiskScanService.cs) für `extras`, `featurettes`, `@eaDir`, `-trailer` und Ähnliches | Ja | M3 |
| Fassungen und Mehrteiler | Radarr erkennt [Fassungen](https://github.com/Radarr/Radarr/blob/99c855c3b86fa534fce33d0357fd76f5622a09c7/src/NzbDrone.Core/Parser/Parser.cs) wie „Director's Cut“ und [lehnt CD1/CD2 ab](https://github.com/Radarr/Radarr/blob/99c855c3b86fa534fce33d0357fd76f5622a09c7/src/NzbDrone.Core/MediaFiles/MovieImport/Specifications/NotMultiPartSpecification.cs) | Fassungen ja; Mehrteiler erkennen und nachfragen | M2 |
| Systemprüfung | Unter anderem [fehlende Stammordner](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/HealthCheck/Checks/RootFolderCheck.cs), schreibgeschützte Laufwerke, nicht beschreibbarer Papierkorb | Ja | M1 |
| Jellyfin benachrichtigen | Meldet [geänderte Pfade mit Pfadzuordnung](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/Notifications/MediaBrowser/MediaBrowserProxy.cs) | Ja, gleiches Vorgehen | M5 |
| Webhook nach Import | Enthält [Serie, Folgen, Pfad und Quelle](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/Notifications/Webhook/WebhookImportPayload.cs) | Nein, Sonarr und Radarr sind nicht im Einsatz (E2) | – |
| Qualitätsprofile | Ersetzt nur bei besserer Qualität oder Punktzahl | Vereinfacht: Rangliste statt Punktesystem | M4 |
| Custom Formats, Kalender, Indexer, Download-Clients, Import-Listen | – | Nein, siehe Nicht-Ziele | – |

**Umfang des Parsers:** Sonarr hat rund 1.700 und Radarr rund 1.100 Testfälle allein für das Lesen von Namen. Ein eigener Parser
wird das nicht erreichen. Er deckt deshalb die Muster ab, die im Bestand vorkommen, und fragt sonst nach.

**Lücke der Vorbilder:** Im Sonarr-Parser kommen „Staffel“ und „Folge“ nicht vor, auch nicht in den Tests. Bekannt ist dagegen die
deutsche Kennzeichnung [`DL` und `ML`](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/Parser/LanguageParser.cs) (Deutsch plus Originalton). Deutsche Benennung ist damit unser
eigentlicher Mehrwert.

### 3.3 Aus tinyMediaManager, FileBot, Bazarr, Tdarr und TRaSH Guides

| Vorbild | Gelernt | Entscheidung | Meilenstein |
|---|---|---|---|
| tinyMediaManager | [Vorabplan](https://gitlab.com/tinyMediaManager/tinyMediaManager/-/blob/36a40b73bedfe9c465936b9f663a023b2f309bc3/src/main/java/org/tinymediamanager/core/movie/renamer/MovieRenamePreflight.java): alle Quell- und Zielpfade berechnen und doppelte Ziele melden, bevor etwas bewegt wird | Ja, entspricht unserem `OperationPlan` | M0 |
| tinyMediaManager | [Sperrliste für gefährliche Ordner](https://gitlab.com/tinyMediaManager/tinyMediaManager/-/blob/36a40b73bedfe9c465936b9f663a023b2f309bc3/src/main/java/org/tinymediamanager/core/DatasourceFolderGuard.java): Laufwerkswurzel, Systemordner, eigenes Datenverzeichnis | Ja, beim Anlegen einer Freigabe | M1 |
| tinyMediaManager | [Staffelwörter in vielen Sprachen](https://gitlab.com/tinyMediaManager/tinyMediaManager/-/blob/36a40b73bedfe9c465936b9f663a023b2f309bc3/src/main/java/org/tinymediamanager/core/tvshow/TvShowEpisodeAndSeasonParser.java), auch „Staffel“ | Ja | M2 |
| tinyMediaManager | Quelle [fernsehserien.de](https://gitlab.com/tinyMediaManager/tinyMediaManager/-/blob/36a40b73bedfe9c465936b9f663a023b2f309bc3/src/main/java/org/tinymediamanager/scraper/fernsehserien/FernsehserienParser.java): ganze Serie auf einer Seite, mit Staffel, Folge, deutschem und Originaltitel und deutschem Sendedatum | Zusatzquelle neben wunschliste.de | M2 |
| tinyMediaManager | Wählbare Reihenfolge: Ausstrahlung, DVD, absolut, alternativ | Ja, je Serie | M2 |
| FileBot | Kommandozeile ordnet [von Haus aus streng](https://www.filebot.net/cli.html) zu, „großzügig“ muss man einschalten | Bestätigt die Leitregel | M2 |
| FileBot | Wahl zwischen Verschieben, Kopieren, Hardlink und Probelauf; Verlauf mit Rückgängig | Ja | M1, M2 |
| Bazarr | Sprachprofil: Untertitel nur verlangen, [wenn der Ton nicht schon passt](https://github.com/morpheus65535/bazarr/blob/5406d98d5efa630f7f491216133d81905a819431/bazarr/subtitles/indexer/profile_requirements.py); Forced und Hörgeschädigte getrennt | Ja, als Regel ohne Download | M4 |
| Tdarr | [Originalsprache plus Wunschsprachen behalten](https://github.com/HaveAGitGat/Tdarr_Plugins/blob/d0d976428480bd3c550981da4fb57d246a137607/Community/Tdarr_Plugin_henk_Keep_Native_Lang_Plus_Eng.js); Spuren **ohne** Sprachangabe bleiben immer | Ja | M4 |
| Tdarr | [Laufzeit vor und nach der Bearbeitung vergleichen](https://github.com/HaveAGitGat/Tdarr_Plugins/blob/d0d976428480bd3c550981da4fb57d246a137607/FlowPluginsTs/CommunityFlowPlugins/file/compareFileDurationRatio/1.0.0/index.ts), Vorgabe 99,5 bis 100,5 % | Ja, als Prüfung vor dem Tausch | M4 |
| TRaSH Guides | Getrennte [Namensvorlagen für Jellyfin](https://github.com/TRaSH-Guides/Guides/blob/246d7a82c141eb7bbeebed5adb1c5918d4877e61/docs/json/radarr/naming/radarr-naming.json) mit `[tmdbid-…]` in Ordner und Datei | Bestätigt unsere Vorlage, Technikangaben wahlweise | M2 |

### 3.4 Was wir bewusst anders machen

- **Erst sichern, dann ersetzen:** Sonarr legt beim Upgrade die alte Datei in den Papierkorb und überträgt [danach die
  neue](https://github.com/Sonarr/Sonarr/blob/f8e9c8e6c363f4d8a225332f772afcff858f1109/src/NzbDrone.Core/MediaFiles/UpgradeMediaFileService.cs). Ohne eingerichteten Papierkorb wird sie direkt gelöscht. Wir übertragen zuerst
  vollständig unter einem Zwischennamen und tauschen dann. Der Papierkorb ist immer an.
- **Fehler gehören in die Oberfläche:** Scheitert in Sonarr das Umbenennen einer Datei, steht es nur im Protokoll. Bei uns hat jede
  Datei ein sichtbares Ergebnis.
- **Ganzer Stapel statt Datei für Datei:** Konflikte werden gegen den Endzustand aller Dateien geprüft.

### 3.5 Lizenzen und Grenzen der Recherche

Sonarr, Radarr, Bazarr und Tdarr_Plugins stehen unter GPL-3.0. Daraus kommen **nur Ideen, kein Code, keine Regex-Muster und keine
Testdaten**. tinyMediaManager (Apache-2.0) und TRaSH Guides (MIT) erlauben die Übernahme mit Lizenzhinweis; vorgesehen ist sie
nicht. MediaTaqqer selbst steht künftig unter MIT (E12); GPL-Code darf deshalb auch später nicht hinein.

Nicht geprüft: Verhalten der laufenden Programme (nur Code und Doku gelesen) und der nicht öffentliche Code von FileBot.

fernsehserien.de: Die `robots.txt` sperrte am 24.12.2026 nur GPTBot. Im [Impressum](https://www.fernsehserien.de/impressum) steht
aber, der Inhalt sei „nur zum privaten Gebrauch bestimmt“ und „Vervielfältigung jeglicher Art“ nur mit schriftlicher Genehmigung
gestattet. Paket 2.9 ist deshalb zurückgestellt, bis der Betreiber zustimmt oder der Projektinhaber anders entscheidet. Für
wunschliste.de bleibt es beim Abruf auf Knopfdruck, einer Seite je Serie und einem Tag Zwischenspeicher.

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
- Über Dateisystemgrenzen und auf Netzlaufwerken: unter Zwischennamen kopieren, Größe prüfen, umbenennen, erst dann die Quelle
  entfernen. Beim Ersetzen geht die alte Datei erst in den Papierkorb, wenn die neue vollständig daneben liegt.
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

### 4.5 Prüfregeln beim Einsortieren

Jede Regel ist eine eigene Klasse mit eigenem Test und liefert einen Grund. Alle Regeln laufen immer durch, damit alle Gründe
gleichzeitig sichtbar sind. Schlägt eine Regel selbst fehl, gilt die Datei als „Prüfen“, nie als „Sicher“.

| Regel | Folge |
|---|---|
| Folge oder Staffel unbekannt, Datei steht für eine ganze Staffel | Offen |
| Angaben in Datei- und Ordnername widersprechen sich | Prüfen |
| Folge auf mehrere Dateien verteilt (`S01E05a`), Film in Teilen (CD1/CD2) | Prüfen |
| Laufzeit passt nicht: Beispielvideo, oder Doppelfolge als Einzelfolge benannt | Prüfen |
| Titel fehlt oder heißt noch „TBA“ | Prüfen |
| Vorhandene Datei enthält mehr Folgen oder hat bessere Qualität | Prüfen |
| Keine Tonspur, Datei wird noch geschrieben oder entpackt | Gesperrt |
| Zu wenig Speicher, Zielordner fehlt oder ist schreibgeschützt | Gesperrt |

„Gesperrt“ betrifft den Zustand der Datei oder des Ziels, nicht die Zuordnung, und wird beim nächsten Prüfen neu bewertet.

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

### M0 – Richtig umbenennen (v1.4.0) ✅

Behebt Fehler, die heute falsche Dateinamen erzeugen. Unabhängig von allem Weiteren und **zuerst umzusetzen**.

| Paket | Inhalt | Größe |
|---|---|---|
| 0.1 | Ausdrückliche Zuordnung Datei → Folge statt Listenposition; fehlende Folge als eigene Zeile, Staffelprüfung, Doppelfolgen (F1–F3) | M |
| 0.2 | Stapel in zwei Phasen über Zwischennamen; Konfliktprüfung gegen den Endzustand; bei Fehler Rückkehr zum Ausgangsnamen (F4) | M |
| 0.3 | Fehler aus TMDb und Verzeichnisscan anzeigen, Schlüsseltest in den Einstellungen (F5) | S |
| 0.4 | Compliance: externe Untertitel, mehrere Standardspuren, vollständige ISO-639-Zuordnung, Abbrechen (F6, F7) | M |
| 0.5 | CI baut das Docker-Image, ruft Startseite und `blazor.web.js` ab und testet mit echtem MKVToolNix und ExifTool | S |

**Abnahme:** Für die drei nachgestellten Fälle aus 2.1 gibt es Tests, die heute fehlschlagen und danach bestehen. Keine Datei ohne
erkannte Folge kann ausgeführt werden. Verschieben um eins funktioniert.

### M1 – Fundament (v2.0.0) ✅

| Paket | Inhalt | Größe |
|---|---|---|
| 1.1 | .NET 11, zentrale Paketversionen, Warnungen als Fehler (eigener PR, wie bei ComicBäqqer) | S |
| 1.2 | Aufteilung in Core, Library und Web, ohne Verhaltensänderung | M |
| 1.3 | Freigaben: `FileAccessPolicy`, Ordnerdialog zeigt nur noch Freigaben; Sperrliste für Laufwerkswurzeln, Systemordner und das eigene Datenverzeichnis | M |
| 1.4 | `AppDatabase`, Verlauf mit dauerhaftem Rückgängig, auch für MKV-Flags | L |
| 1.5 | `JobService`, bestehende Vorgänge laufen als Auftrag; Auftragsleiste | L |
| 1.6 | Papierkorb mit Aufbewahrung, Speicherprüfung vor dem Start | M |
| 1.7 | Optionale Anmeldung, `/health`, Systemprüfung (Werkzeuge, fehlende oder schreibgeschützte Freigaben, Papierkorb, Speicher, TMDb) | M |

**Bruch:** Ohne eingerichtete Freigabe gibt es keinen Dateizugriff. Beim ersten Start schlägt ein Assistent die zuletzt benutzten
Ordner vor; im Container ist `/media` vorbelegt. Daher Version 2.0.0.

**Abnahme:** Browser während eines Auftrags schließen, neu öffnen: Der Auftrag läuft weiter. Nach einem Neustart lässt sich eine
Umbenennung vom Vortag zurücknehmen. Pfade außerhalb der Freigaben sind auch über Symlinks nicht erreichbar.

### M2 – Eingang (v2.1.0) ✅

| Paket | Inhalt | Größe |
|---|---|---|
| 2.1 | TMDb-Quelle mit Cache, Begrenzung der Anfragen und klaren Fehlern | M |
| 2.2 | Neuer Release-Parser: Titel, Jahr, Staffel/Folge, absolute Nummer, Datum, Auflösung, Quelle, HDR, Sprache, Gruppe, Fassung; auch Ordnernamen (G5) | L |
| 2.3 | Zuordnung mit Sicherheitsstufe und Begründung (4.4), Prüfregeln (4.5), gemerkte Entscheidungen. Spuren und Laufzeit der Eingangsdateien über `mkvmerge -J`; andere Formate brauchen kein `ffprobe`, die Laufzeit liefert dort TagLib | L |
| 2.4 | Namensvorlagen für Serien-, Staffel- und Filmordner sowie Dateien; Jellyfin-Vorgaben mit `[tmdbid-…]` und Versionen ` - 1080p` (G6). **Titelsprache einstellbar** (Vorgabe Deutsch), fehlt der Titel in dieser Sprache, gilt immer der Originaltitel | M |
| 2.5 | Eingangsseite für Serien **und** mehrere Filme (G4); Beispielvideos und Beifang aussortieren | L |
| 2.6 | Einsortieren: **Verschieben als Vorgabe**, je Eingangsordner umstellbar auf Kopieren oder Hardlink (nur innerhalb derselben Netzwerkfreigabe möglich). Vorhandene Datei: nachfragen, ob überspringen, als Version ablegen oder ersetzen | M |
| 2.7 | Vorhandene Zielordner wiederfinden, auch ohne `[tmdbid-…]`: über ID im Namen, NFO-Datei oder Titel und Jahr. Neue Folgen landen im bestehenden Ordner, es entsteht kein zweiter | M |
| 2.8 | Deutsche Muster: „Staffel 1 Folge 3“, `DL`/`ML`, Umlaute und ihre Umschreibungen (`ae`, `ue`), deutsche und Originaltitel gleichwertig suchen | M |
| 2.9 | **Zurückgestellt** (siehe 3.5): fernsehserien.de als zweite deutsche Episodenquelle. Umgesetzt ist der Abgleich des Folgentitels im Dateinamen mit TMDb | M |
| 2.10 | Specials (`Season 00`) und alternative Episodenreihenfolgen (DVD, absolut) je Serie über TMDb-Episodengruppen | M |

Standardvorlagen nach Jellyfin-Dokumentation:

```
Filme:  {Titel} ({Jahr}) [tmdbid-{TmdbId}]/{Titel} ({Jahr}) [tmdbid-{TmdbId}]{ - Version}.mkv
Serien: {Serie} ({Jahr}) [tmdbid-{TmdbId}]/Season {Staffel:00}/{Serie} S{Staffel:00}E{Folge:00} {Titel}.mkv
```

**Abnahme:** Ein gemischter Ordner mit Staffelpaket, drei Filmen, Untertiteln und Beispielvideo wird ohne Tippen vorgeschlagen.
Der Parser besteht eine Sammlung von mindestens 200 echten Namensmustern. Unsichere Treffer sind nie vorausgewählt. Eine neue Folge
einer vorhandenen Serie landet in deren Ordner, auch wenn dieser keine ID trägt.

### M3 – Bibliothek (v2.2.0) ✅

| Paket | Inhalt | Größe |
|---|---|---|
| 3.1 | Index: Scan mit Fortschritt, Spuren aus 2.3, nur geänderte Dateien neu lesen; Extras und Systemordner ausschließen | L |
| 3.2 | Bestandsimport: Ordner zu Titeln zuordnen, vorhandene IDs und NFO-Dateien auswerten (baut auf 2.7 auf) | L |
| 3.3 | Bibliotheksansicht, Titelseite, Filter, Mehrfachauswahl; Bestand auf Wunsch **je Titel** nach Vorlage umbenennen | L |
| 3.4 | Berichte: fehlende Folgen, Dubletten (gleiche Folge, mehrere Dateien), Titel ohne ID | M |

**Abnahme:** Ein zweiter Scan ohne Änderungen liest keine Mediendatei erneut. Eine Staffel mit Lücke zeigt genau die fehlenden,
bereits ausgestrahlten Folgen. Der Bestand lässt sich löschen und verlustfrei neu aufbauen.

### M4 – Qualität und Spuren (v2.3.0) ✅

| Paket | Inhalt | Größe |
|---|---|---|
| 4.1 | Profile ersetzen die Compliance-Presets: Regeln je Titelart oder Titel, zum Beispiel „Deutsch“ oder „Anime: Originalton mit deutschen Untertiteln“ | M |
| 4.2 | Verstöße im Bestand statt nur im Einzelscan, Sammelbehebung als Auftrag | M |
| 4.3 | Sprache unbekannter Spuren setzen, einzeln oder für die ganze Staffel; Spuren ohne Sprachangabe werden nie entfernt | S |
| 4.4 | Remux über `mkvmerge`: Spuren entfernen und sortieren, externe Untertitel einbetten; Original in den Papierkorb, Ergebnis wird vor dem Tausch geprüft | L |
| 4.5 | Rangliste der Qualität, Empfehlung bei Dubletten; gelöscht wird nur nach Bestätigung | M |

**Abnahme:** Nach einem Remux stimmen Laufzeit (99,5 bis 100,5 %) und verbleibende Spuren mit dem Plan überein, sonst bleibt das Original. Bestehende
Presets werden übernommen.

### M5 – Jellyfin-Anbindung (v2.4.0) ✅

| Paket | Inhalt | Größe |
|---|---|---|
| 5.1 | Verbindung mit API-Schlüssel und Pfadzuordnung; nach dem Einsortieren nur geänderte Pfade aktualisieren | M |
| 5.2 | Abgleich: Was hat Jellyfin nicht oder falsch erkannt? | M |
| 5.3 | Allgemeiner Webhook für Ereignisse, nutzbar mit Home Assistant | S |

### M6 – Betrieb und Automatik (v2.5.0) ✅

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
    M1 --> M2["M2 Eingang"]
    M2 --> M3["M3 Bibliothek"]
    M3 --> M4["M4 Spuren"]
    M2 --> M5["M5 Jellyfin"]
    M2 --> M6["M6 Automatik"]
```

Der Eingang kommt vor der Bibliothek (E8). Bis M3 prüft er vorhandene Dateien deshalb nur im jeweiligen Zielordner, nicht im
gesamten Bestand. Ein Film, der unter anderem Namen an anderer Stelle liegt, fällt erst mit M3 als Dublette auf.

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
| Der Eingang legt neben einem alten Serienordner einen zweiten mit ID an | Vorhandene Ordner zuerst suchen (2.7), bei mehreren Kandidaten nachfragen |
| Hardlinks: MKV-Änderungen verändern auch die Quelldatei | Vor Änderungen auf Mehrfachverweise prüfen und erst kopieren |
| wunschliste.de ändert die Seite | Bleibt optionale Zusatzquelle, TMDb ist Hauptquelle |
| Funktionsumfang wächst ins Uferlose | Nicht-Ziele in Abschnitt 1, neue Ideen erst in `docs/IDEAS.md` |

## 9. Entscheidungen

Getroffen am 24.12.2026.

| Nr. | Thema | Entscheidung | Betrifft |
|---|---|---|---|
| E1 | Betrieb | Docker auf dem Server, Medien als eingebundenes Netzlaufwerk | M1, M2 |
| E2 | Sonarr/Radarr | Nicht im Einsatz, MediaTaqqer ist allein zuständig | M2, M6 |
| E3 | Eingang | Verschieben aus dem Eingangsordner; Kopieren und Hardlink einstellbar | M2 |
| E4 | Spuren | Deutsch und Originalsprache; alles andere nur melden, nichts automatisch entfernen | M4 |
| E5 | Nummerierung | Anime mit absoluter Nummer, DVD-Reihenfolge je Serie wählbar, Datum nur erkennen | M2 |
| E6 | Bestand umbenennen | Vorlage mit `[tmdbid-…]` nur für neue Titel; Bestand auf Wunsch je Titel | M2, M3 |
| E7 | Anmeldung | Ein lokales Passwort, abschaltbar; Zugriff nur im Heimnetz | M1 |
| E8 | Reihenfolge | Eingang, dann Bibliothek | M2, M3 |
| E9 | Titelsprache | Einstellbar, Vorgabe Deutsch; Rückfall immer auf den Originaltitel | M2 |
| E10 | Zweite Datei, Technikangaben | Nachfragen; Auflösung im Namen nur bei mehreren Versionen | M2, M4 |
| E11 | NFO und Bilder | Macht Jellyfin; MediaTaqqer schreibt keine und lässt vorhandene stehen | M5 |
| E12 | Lizenz | MIT | Repo |
