# Plan 02 – Eigene Kategorien: mehr als Serien und Filme

> **Status:** Entwurf vom 28.12.2026 auf dem Stand v2.5.0. **K1 bis K4 sind umgesetzt** (K1 bis K3 am 28.12.2026, K4 am 29.12.2026, noch
> nicht veröffentlicht), K5 entfällt. Entscheidungen stehen in [Abschnitt 11](#11-entscheidungen). Abschnitt 2 beschreibt den Stand vor K1.
> Auf welche Festplatte ein neuer Titel kommt, plant [Plan 03](03-intelligente-speicherverteilung.md). Dieser Plan liefert dafür nur
> die Ordnerliste je Kategorie. Übergabe und Unterschiede stehen in 3.6.

## 1. Zielbild

Heute kennt MediaTaqqer genau zwei Bibliotheken: Filme und Serien. Wer Anime, Dokus oder Kinderfilme getrennt hält, kann zwar weitere
Ordner eintragen, sie sind aber nur „noch ein Serienordner“: ohne Namen, ohne eigenes Profil und ohne eigene Regeln. Neue Titel landen
immer im ersten.

Künftig legt der Nutzer Kategorien selbst an:

1. **Anlegen ohne Programmierung:** Name, Symbol, Art (Serien oder Filme) und Ordner genügen. Alles andere übernimmt die Vorgaben.
2. **Eigene Regeln je Kategorie:** Benennung, Titelsprache und Spurenprofil dürfen abweichen, zum Beispiel Originalton für Anime.
3. **Der Eingang sortiert mit:** Neue Titel kommen in die passende Kategorie. Ist die Wahl nicht eindeutig, fragt MediaTaqqer.

**Leitregel** aus Plan 01 bleibt: Lieber nachfragen als falsch einsortieren. Dazu kommt: Wer nichts einrichtet, merkt keinen Unterschied.

### Nicht-Ziele

- Keine Musik, Bücher oder Fotos. Eine Kategorie enthält Videos.
- Keine frei programmierbaren Regeln, keine verschachtelten Bedingungen, keine Unterkategorien.
- Kein automatisches Umräumen: Kategorien anlegen, ändern oder löschen bewegt nie eine Datei.
- Keine Auswahl nach freiem Platz und kein Verteilen auf Platten. Das ist Plan 03.
- Die Einzelwerkzeuge (*Serien & Filme*, *Ordner packen*, MKV-Editor, Metadaten) arbeiten ohne Bibliothek und bleiben, wie sie sind. Ihr
  eigener Typ `MediaType` (`Core/Media/MediaFile.cs`) hat mit Kategorien nichts zu tun.

## 2. Ist-Zustand (v2.5.0)

### 2.1 Datenmodell

`MediaKind { Show, Movie }` (`Core/Import/ImportModels.cs`) trägt heute zwei Bedeutungen: **wie** ein Titel aufgebaut ist (Staffeln oder
einzelner Film, `tv` oder `movie` bei TMDb) und **wohin** er gehört. Dieser Plan trennt beides: `MediaKind` bleibt der Aufbau, die Kategorie
wird das Ziel.

### 2.2 Fundstellen

Pfade ohne Projekt beziehen sich auf `src/MediaTaqqer.Library/`, `Core/` steht für `src/MediaTaqqer.Core/`, `Web/` für `src/MediaTaqqer/`.

| Bereich | Fundstelle | Heute fest verdrahtet |
|---|---|---|
| Ordner | `Core/Import/ImportSettings.cs` `LibrarySettings`; `Settings/AppSettings.cs:29` `Libraries` | Flache Liste aus Art und Pfad. Kommentar: „Neue Titel kommen in den ersten passenden“ |
| Prüfung der Einstellungen | `Settings/ImportSettingsValidator.cs` | Eingang gegen Zielordner, Doppelte nur bei gleicher Art **und** gleichem Pfad |
| Benennung | `AppSettings.LibraryNaming`; `Core/Naming/LibraryNaming.cs`, `LibraryNamingSettings.cs` | Ein Satz Vorlagen für alles |
| Umbenennen im Bestand | `Catalog/TitleRenamer.cs:48`, `:287` | Dieselben globalen Vorlagen, Zweig Film oder Serie |
| Zuordnung | `Import/TitleMatcher.cs:21` | Folge erkannt = Serie, sonst Film |
| Online-Suche | `Import/TitleMatcher.cs:46`, `:73`, `:150`; `Online/TMDbService.cs`; `Import/EpisodeResolver.cs` | `TMDbService` kann je Aufruf eine Sprache, die Aufrufer reichen keine durch. Genres werden nicht gelesen |
| Zielordner | `Import/ImportPlanner.cs:112` `FindTitleFolder` | Sucht in allen Ordnern der Art, neue Titel in `libraries[0]` (`:158`); Texte „Filme“/„Serien“ (`:115`) |
| Prüfregeln | `Core/Import/ImportRules.cs:47`, `:86`, `:90` | Hängen am Aufbau, nicht am Ziel. **Bleiben so** |
| Eingang | `InboxSettings`; `Import/InboxSession.cs`; `Web/Services/InboxWatchService.cs:31` | Keine Zielangabe je Eingang |
| Verzeichnis | `Catalog/LibraryCatalog.cs`, `CatalogModels.cs` | Spalte `kind`, `path` eindeutig, `catalog_manual_matches` ohne Art |
| Einlesen | `Catalog/LibraryScanner.cs:58`, `:150` `FindTitles` | Serien: jeder Unterordner ein Titel. Filme: `FindMovies` steigt ab |
| Spurenprofile | `AppSettings.MovieProfile`/`ShowProfile`; `Catalog/ProfileSet.cs:24` | Zwei Vorgaben nach Art, dazu Abweichungen je Titel |
| Compliance | `Compliance/ComplianceModels.cs` `CompliancePreset` | Profile selbst sind frei anlegbar, nur ihre Zuweisung kennt zwei Fälle |
| Berichte | `Catalog/LibraryReports.cs:16`, `:29`, `:48`; `LibraryOverview.cs:36` | Fehlende Folgen und Fassungen nach Art; „gleicher Titel“ über alle Ordner |
| Jellyfin | `Jellyfin/JellyfinPathMapper.cs:64`; `JellyfinCheck.cs:53`, `:131`; `JellyfinUpdater.cs:116` | Zuordnung je Ordner (passt), Vorschlag nach `movies`/`tvshows` |
| Systemprüfung | `Health/SystemCheck.cs` | Prüft Freigaben, aber keine Zielordner |
| Navigation | `Web/Components/Layout/NavMenu.razor` | Ein fester Eintrag „Bibliothek“ |
| Bibliotheksseite | `Web/Components/Pages/LibraryPage.razor:44`, `:154`, `:175`, `:283` | Umschalter `Kinds` mit Alle, Filme, Serien |
| Titelseite | `Web/Components/Pages/LibraryTitle.razor:42`, `:72`, `:146` | TMDb-Link, Vorgabeprofil, Ansicht nach Art |
| Eingangsseite | `Web/Components/Pages/Inbox.razor:132`, `:319`; `Shared/AssignTitleDialog.razor:15` | Symbol und Ordnerauswahl nach Art |
| Einstellungen | `Web/Components/Settings/ImportSettingsEditor.razor`, `LibraryNamingEditor.razor`, `ProfileSettingsEditor.razor`, `JellyfinCard.razor` | Ordnerliste, Vorlagen und Profile stehen getrennt voneinander |

### 2.3 Befunde, die vor eigenen Kategorien zu klären sind

| Nr. | Befund | Folge | Paket |
|---|---|---|---|
| **B1** | Zielordner dürfen ineinander liegen, etwa `/media/serien` und `/media/serien/anime`. | „anime“ gilt als eine Serie, und der Lauf über den äußeren Ordner entfernt die Titel des inneren am Ende aus dem Verzeichnis. | 1.3 |
| **B2** | Derselbe Ordner ist als Serien- **und** Filmordner erlaubt, `catalog_titles.path` aber eindeutig. | Der zuletzt gelesene Eintrag gewinnt, das Ergebnis ist zufällig. | 1.3 |
| **B3** | Ein nicht erreichbarer Ordner sperrt jede Datei derselben Art (`ImportPlanner.cs:133`). | Fällt die Platte mit den Anime aus, steht auch der Import aller anderen Serien. | Plan 03, V1 (dort B4) |
| **B4** | `MatchAsync` (`LibraryScanner.cs:308`) prüft beim Auffrischen weder Art noch Sprache. | Nach einem Wechsel bleibt der alte Titel bis zu sieben Tage stehen. | 1.4, 3.2 |
| **B5** | Handzuordnungen speichern nur die TMDb-ID, nicht die Art. | Wechselt ein Ordner von Serien zu Filmen, wird die Serien-ID als Film-ID gelesen. | 1.4 |
| **B6** | `BackupService.cs:107` schreibt in jede Sicherung das Datenschema der **laufenden** Version, auch vor dem Versionswechsel. | Steigt `DataSchema`, lehnt die alte Version genau die Sicherung ab, die den Rückweg sichern soll. | 5.1 |

> **Stand nach K1:** B1, B2 und B5 sind mit Tests nachgestellt und behoben, B4 für den Wechsel der Art. Der Wechsel der Sprache ist mit K3
> (3.2) behoben. B3 ist mit Plan 03, V1 behoben. B6 bleibt offen, betrifft aber erst eine höhere Schemanummer.

## 3. Zielmodell

### 3.1 Eigenschaften einer Kategorie

`LibraryCategory` liegt in `Core/Import/` und ersetzt `LibrarySettings` überall außer in der Datei (siehe 4.1).

| Eigenschaft | Typ | Bedeutung | Vorgabe |
|---|---|---|---|
| `Id` | Text | Kennung wie `anime`. Entsteht einmal aus dem Namen und ändert sich **nie**. Steht in Eingängen und Links | aus Name, bei Gleichheit `anime-2` |
| `Name` | Text | Anzeige, jederzeit änderbar, eindeutig ohne Groß-/Kleinschreibung | – |
| `Icon` | Schlüssel | Aus einer festen Liste von etwa 16 Symbolen, z. B. `tv`, `movie`, `anime`, `nature`, `child` | nach Art |
| `Color` | Schlüssel | Aus acht Farben, die auf hellem und dunklem Grund lesbar sind. Nie einziges Merkmal | keine |
| `Kind` | `MediaKind` | Aufbau: Serien oder Filme, ab K5 auch Sonstiges. Nach dem Anlegen fest | – |
| `Folders` | Liste von Pfaden | Ein oder mehrere Ordner, auch auf verschiedenen Platten. Die Reihenfolge zählt | leer |
| `Naming` | `LibraryNamingSettings?` | Eigene Vorlagen, `null` = globale | `null` |
| `TitleLanguage` | Text? | Sprache der Titel und Folgen, `null` = `TmdbLanguage` | `null` |
| `Profile` | Text | Name des Spurenprofils | `Deutsch` |
| `IsDefault` | Ja/Nein | Auffangkategorie: Dorthin kommt, was keine Regel trifft. Genau eine je Art | erste der Art |
| `Rules` | `CategoryRules` | Originalsprachen und TMDb-Genres, siehe 3.4 | leer |

`Icon` und `Color` sind in Core reine Texte. Erst die Oberfläche übersetzt sie in MudBlazor-Symbole und Farben; Unbekanntes zeigt das
Symbol der Art.

**Beispiel**

| Kategorie | Art | Ordner | Regel | Abweichung |
|---|---|---|---|---|
| Serien (Auffang) | Serien | `/media/serien`, `/media2/serien` | – | – |
| Anime | Serien | `/media/anime` | Sprache `ja` **und** Genre Animation | Profil „Anime: Originalton mit deutschen Untertiteln“ |
| Doku-Serien | Serien | `/media/dokus` | Genre Dokumentarfilm | – |
| Filme (Auffang) | Filme | `/media/filme` | – | – |

### 3.2 Was bleibt global, was gehört zur Kategorie?

| Global | Je Kategorie |
|---|---|
| TMDb-Schlüssel, Standardsprache, Zwischenspeicher | Abweichende Titelsprache |
| Standardvorlagen, Umlaute ersetzen | Abweichende Vorlagen |
| Spurenprofile selbst (`presets/*.json`) | Welches Profil gilt |
| Profil eines einzelnen Titels (hängt an Art und TMDb-ID, geht weiterhin vor) | – |
| Freigaben, Papierkorb, Sicherungen, Verlauf | Ordner innerhalb der Freigaben |
| Jellyfin-Adresse, Schlüssel und Pfadliste `JellyfinSettings.Paths` | – (die Pfadliste zeigt die Oberfläche nach Kategorie gruppiert) |
| Eingangsordner mit Verschieben/Kopieren und Überwachung | Regeln, was hineingehört |

**Jellyfin** bleibt je Ordner zugeordnet, denn Jellyfin kennt nur Pfade und eine Kategorie kann auf mehreren Platten liegen. Bestehende
Zuordnungen gelten damit unverändert weiter.

**TMDb-Verhalten** folgt allein aus der Art (`tv` oder `movie`). Einen eigenen Schalter je Kategorie gibt es nicht.

### 3.3 Die Kategorie eines Titels ergibt sich aus seinem Pfad

Das Verzeichnis speichert **keine** Kategorie. Welche gilt, sagt allein der Ordner, unter dem der Titel liegt. Das übernimmt
`CategorySet` in Core: `FindByPath(path)`, `FindById(id)`, `GetDefault(kind)`, `GetFolders()`.

- Umbenennen, Symbol, Profil oder Sprache ändern braucht keinen Eingriff in die Datenbank.
- Es gibt keinen zweiten Stand, der veralten kann. Die Dateien auf der Platte bleiben die Wahrheit (Plan 01, 4.3).
- Eindeutig ist das nur, wenn sich Ordner nicht überlappen. Deshalb gehört B1 in den ersten Meilenstein.

Liegt ein Titel unter keinem eingestellten Ordner, zeigt ihn die Bibliothek als „Ohne Kategorie“, bis das nächste Einlesen ihn entfernt.

### 3.4 Wohin kommt ein neuer Titel?

Zuerst bestimmt `TitleMatcher` wie bisher Art und Titel. Danach entscheidet `CategorySelector` (Core, ohne Netz und Dateizugriff). Die erste
zutreffende Zeile gilt:

| Schritt | Bedingung | Ergebnis |
|---|---|---|
| 1 | Von Hand gewählt | Diese Kategorie |
| 2 | Der Titel hat schon einen Ordner, egal in welcher Kategorie | Dorthin. Widerspricht das der festen Kategorie des Eingangs: **Prüfen** |
| 3 | Der Eingang hat eine feste Kategorie | Diese. Passt die Art nicht (Film im Anime-Eingang): **Prüfen** |
| 4 | Genau eine Kategorie der Art hat passende Regeln | Diese |
| 5 | Mehrere passen (Anime-Doku) | Auffangkategorie als Vorschlag, **Prüfen** mit Nennung der Kandidaten |
| 6 | Keine passt | Auffangkategorie. **Prüfen**, wenn TMDb zu einer Regel keine Angabe hat oder eine andere Kategorie der Art keine Regeln hat |

Der letzte Punkt ist Absicht: Legt jemand „Anime“ ohne Regel an, kann MediaTaqqer nicht wissen, was dorthin gehört. Es fragt dann bei jedem
**neuen** Titel einmal. Weitere Folgen finden über Schritt 2 ihren Ordner. Mit nur einer Kategorie je Art fragt es nie, also bleibt nach der
Übernahme alles wie heute.

**Eine Regel** besteht aus höchstens zwei Angaben: Originalsprache und Genre. Innerhalb einer Angabe genügt ein Treffer, beide zusammen
müssen zutreffen. Die Originalsprache liest MediaTaqqer schon, die Genres kommen in derselben TMDb-Antwort mit und kosten keine zusätzliche
Anfrage. Animation (16) und Dokumentarfilm (99) heißen bei Serien und Filmen gleich, andere Genres unterscheiden sich; die Auswahl zeigt
deshalb nur die der jeweiligen Art.

Automatisch einsortiert wird weiterhin nur, was „Sicher“ ist. Jede Prüfung aus dieser Tabelle verhindert das.

### 3.5 Titelsprache

Der Abgleich bleibt unabhängig von der Kategorie, denn er sucht ohnehin in deutschen, Original- und weiteren Titeln. Erst wenn die Kategorie
feststeht, holt der Planer Titel und Folgentitel in ihrer Sprache, falls diese von der globalen abweicht. So entsteht kein Kreis („Sprache
hängt an Kategorie, Kategorie am Titel“). Ist TMDb dabei nicht erreichbar, ist die Datei gesperrt, statt mit falschem Namen einsortiert zu
werden.

### 3.6 Schnittstelle zu Plan 03

- Plan 02 liefert `Folders`: eine geordnete Liste je Kategorie. Neue Titel kommen in den **ersten** Ordner, genau wie heute.
- Die Auswahl steckt danach in **einer** Methode (`GetFolderForNewTitle`, heute `ImportPlanner.cs:158`). Plan 03 ersetzt nur diese.
- Reihenfolge der Fragen: erst *welche Kategorie* (Plan 02), dann *welcher Ordner darin* (Plan 03). Plan 03 wechselt nie die Kategorie.
- Die Strategie aus Plan 03 wird eine weitere Eigenschaft der Kategorie, die Reserve bleibt global. `StorageCategories.For` übersetzt
  dort `LibraryCategory` in `StorageCategory`.
- Ordner stehen als Objekt `{ "Path": "…" }` in der Datei. Spätere Angaben je Ordner brauchen dann keine zweite Migration.

**Beim Umsetzen abzustimmen:**

| Thema | Plan 03 | Plan 02 |
|---|---|---|
| Vorhandene Serie, deren Regel heute eine andere Kategorie ergäbe | Bleibt liegen, Stufe „Prüfen“ (Abschnitt 5) | Bleibt liegen, **ohne** Rückfrage, außer der feste Eingang widerspricht. Sonst müsste jede neue Folge eines Anime unter „Serien“ dauerhaft bestätigt werden |
| Ineinander liegende Zielordner | Verboten bei gleicher Art | Verboten bei **jeder** Art, wegen B1 und B2 |
| Einstellungen | `Libraries` bleibt, die Strategie gilt je Art | `Categories` ersetzt sie. Steht K1 vor V2, entfällt der Umzug der Strategie |

## 4. Migration und Abwärtskompatibilität

### 4.1 settings.json

`CategoryMigration` ergänzt in `SettingsService` fehlende Kategorien: beim Laden auf jedem Weg, auch bei Neuanlage und defekter Datei, und
beim Speichern, falls das übergebene Objekt noch keine hat.

| Bisher | Wird zu |
|---|---|
| `Libraries` mit Art Serie, in bisheriger Reihenfolge | Kategorie `serien` („Serien“, Auffang) mit diesen Ordnern |
| `Libraries` mit Art Film | Kategorie `filme` („Filme“, Auffang) |
| `ShowProfile`, `MovieProfile` | `Profile` der jeweiligen Kategorie |
| `LibraryNaming`, `TmdbLanguage`, `ReplaceUmlauts`, `Inboxes`, `Jellyfin` | Unverändert |

- Beide Kategorien entstehen immer, auch ohne Ordner. So geht kein Profil verloren, und Neuinstallation und Übernahme sind derselbe Weg.
- Feste IDs machen den Vorgang wiederholbar. Ist `Categories` vorhanden, passiert nichts.
- Mehrere Serienordner bleiben **eine** Kategorie, denn MediaTaqqer kann nicht wissen, ob der zweite „Anime“ oder nur eine zweite Platte ist.
  Der Editor bietet dafür „Ordner in eigene Kategorie“ an. Dabei wird keine Datei bewegt.

**Alte Felder werden weiter geschrieben.** Beim Speichern füllt `SettingsService` `Libraries`, `MovieProfile` und `ShowProfile` aus den
Kategorien, Auffangkategorie zuerst. Gelesen werden sie nur, wenn `Categories` fehlt.

Der Grund ist der Rückweg: Unter Docker genügt dafür die alte Versionsnummer (`docs/HOSTING.md`), eine Schemaprüfung gibt es dort nicht.
Fände v2.5.0 leere `Libraries` vor, würde das nächste Einlesen das ganze Verzeichnis leeren. Mit den alten Feldern läuft v2.5.0 normal
weiter. Speichert es Einstellungen, gehen die Kategorien verloren; sie stehen dann noch in der Sicherung, die jeder Versionswechsel anlegt.

### 4.2 Übrige Daten

| Daten | Änderung |
|---|---|
| `catalog_titles` | `catalog` Version 4 (K3): neue Spalte `language`, leer erlaubt. Gefüllt wird sie, sobald der Titel das nächste Mal geladen wird |
| `catalog_files`, `catalog_episodes` | Keine |
| `catalog_title_profiles` | Keine, Schlüssel bleibt Art und TMDb-ID |
| `catalog_manual_matches` | `catalog` Version 3: neue Spalte `kind`, leer erlaubt, gefüllt aus `catalog_titles` über den Pfad. Leer heißt wie bisher „gilt immer“ (B5) |
| `import_decisions`, `import_episode_orders` | Keine. Die Kategorie wird nicht gemerkt, der vorhandene Ordner genügt |
| Verlauf | Keine. Er kennt nur Pfade, Rückgängig geht auch nach dem Löschen einer Kategorie |
| `presets/*.json` | Keine |
| `JellyfinSettings.Paths` | Keine |

Veröffentlichte Schritte der Datenbank bleiben unangetastet. v2.5.0 überspringt höhere Versionen und nennt beim Schreiben ihre Spalten
ausdrücklich, kommt mit der zusätzlichen Spalte also zurecht.

### 4.3 Sicherung, Wiederherstellung und Schemanummer

| Stand | `DataSchema` / `configSchemaVersion` | `minConfigSchemaVersion` | Begründung |
|---|---|---|---|
| K1 bis K4 | 1 | 1 | Ältere Versionen verstehen die Daten weiterhin (4.1) |
| K5 (Art „Sonstiges“) | **2** | 1 | v2.5.0 scheitert am unbekannten Wert in `catalog_titles.kind` (`Enum.Parse`) |

- Eine alte Sicherung braucht keine Sonderbehandlung: Sie wird vor allem anderen eingespielt und danach beim Laden übernommen.
- Die Nummer steht an zwei Stellen: `Settings/AppInfo.cs:11` und fest in `.github/workflows/release.yml:96`. K5 ändert beide zusammen.
- **Vor** der Erhöhung muss B6 behoben sein: Die Schemanummer gehört in `settings.json`, und `BackupService` trägt die der gesicherten Daten
  ein (fehlt sie: 1), nicht die des laufenden Programms.

## 5. Auswirkungen je Schicht

### 5.1 Core (`src/MediaTaqqer.Core/`)

| Datei | Änderung |
|---|---|
| `Import/LibraryCategory.cs` (neu) | `LibraryCategory`, `CategoryFolder`, `CategoryRules` |
| `Import/CategorySet.cs` (neu) | Nachschlagen nach Pfad, Kennung und Art |
| `Import/CategorySelector.cs` (neu) | Tabelle aus 3.4, liefert Kategorie, Grund und gegebenenfalls einen `ImportIssue` |
| `Import/ImportModels.cs` | `TitleInfo.Genres` (IDs), `null` = unbekannt |
| `Import/ImportSettings.cs` | `InboxSettings.CategoryId` (`null` = automatisch) |
| `Naming/LibraryNaming.cs`, `Import/LibraryIndex.cs`, `Import/ImportRules.cs` | Unverändert, sie erhalten Vorlagen und Ordner schon von außen |

### 5.2 Library (`src/MediaTaqqer.Library/`)

| Datei | Änderung |
|---|---|
| `Settings/AppSettings.cs`, `SettingsService.cs`, `CategoryMigration.cs` (neu) | `Categories`, Übernahme, alte Felder mitschreiben; `Clone()` kopiert tief |
| `Settings/ImportSettingsValidator.cs` | Regeln aus 7.1 |
| `Online/TmdbResponses.cs`, `TmdbModels.cs` | `genres` lesen |
| `Import/TitleMatcher.cs`, `EpisodeResolver.cs` | Optionale Sprache durchreichen |
| `Import/ImportPlanner.cs` | Ordnersuche über `CategorySet`, neue Titel über `CategorySelector`, danach Vorlagen und Sprache der Kategorie |
| `Import/ImportPlanModels.cs`, `InboxSession.cs` | `ImportSelection.CategoryId`; Plan merkt sich seine Kategorie; Liste nach geänderten Kategorien neu planen |
| `Catalog/LibraryScanner.cs` | Einstellungen einmal je Lauf lesen (heute zweimal, `:68` und `:79`); Sprache der Kategorie; B4 |
| `Catalog/LibraryCatalog.cs` | Spalte `kind` bei Handzuordnungen; Spalte `language` je Titel, damit ein Sprachwechsel auffällt |
| `Catalog/ProfileSet.cs` | `GetDefaultName(CatalogTitle)` statt `GetDefaultName(MediaKind)` |
| `Catalog/TitleRenamer.cs` | Vorlagen der Kategorie. Umbenannt wird weiter nur innerhalb desselben Ordners |
| `Jellyfin/JellyfinPathMapper.cs`, `JellyfinCheck.cs`, `JellyfinUpdater.cs` | Nehmen die Ordner aus `CategorySet`, Logik unverändert |
| `Health/SystemCheck.cs` | Neu: Zielordner fehlt oder ist schreibgeschützt, mit Name der Kategorie |

Keine neuen Pakete und kein neuer Dienst mit eigenem Zustand: `CategorySet` entsteht jeweils aus den geladenen Einstellungen.

### 5.3 Oberfläche (`src/MediaTaqqer/`)

| Bereich | Inhalt |
|---|---|
| **Einstellungen → Kategorien** | Ersetzt Zielordnerliste und Profilauswahl. Je Kategorie eine Karte mit Symbol, Name, Art, Ordnern und Kurzfassung der Regeln; Reihenfolge änderbar |
| **Kategorie bearbeiten** (Dialog) | Oben Name, Symbol, Art, Ordner. Darunter eingeklappt „Abweichend von den Vorgaben“: Vorlagen mit Live-Vorschau (`LibraryNamingEditor`), Titelsprache, Profil, Regeln |
| **Vorlagen beim Anlegen** | „Anime“, „Dokus“ und „Leer“ füllen Symbol, Regel und Profil vor. Reine Starthilfe, danach frei änderbar |
| **Einstellungen → Eingang** | Je Eingangsordner „Kategorie: automatisch“ oder eine feste |
| **Einstellungen → Jellyfin** | Pfadzuordnung nach Kategorie gruppiert |
| **Navigation** | Unter „Bibliothek“ ein Eintrag je Kategorie mit Ordnern, ab zwei Kategorien |
| **Bibliothek** | Kategorien statt „Alle, Filme, Serien“; Adresse `/library?category=anime`, verträgt sich mit `?filter=` |
| **Titelseite** | Kategorie mit Symbol, Vorgabeprofil „laut Anime“ |
| **Eingang** | Symbol und Name der Zielkategorie je Zeile, Grund bei „Prüfen“; Auswahl im `AssignTitleDialog`, wirkt wie heute auf alle Dateien des Titels |

Bearbeitet wird **nur** in den Einstellungen. Eine eigene Seite mit eigenem Speichern verlöre gegen ein offenes Einstellungsformular, denn
`SaveSettingsAsync` ersetzt immer alles. Bestätigung, Ladezustand und Meldungen laufen wie gewohnt über `ISnackbar` und die Auftragsleiste.

## 6. Art „Sonstiges“ (ohne TMDb)

Für Urlaubsvideos, Konzerte oder Kurse gibt es keinen TMDb-Eintrag. Diese Art kommt zuletzt (K5) und kann bewusst wenig:

| Kann | Kann nicht |
|---|---|
| Anzeigen: jeder Unterordner und jedes lose Video im Wurzelordner ist ein Eintrag | Vom Eingang automatisch befüllt werden |
| Größe, Qualität und Spuren, Prüfung gegen das Profil, Sprache unbekannter Spuren setzen | Nach Vorlage umbenennen |
| Suche, Filter, Navigation | Fehlende Folgen, Dubletten, Poster |

Einträge dieser Art zählen nicht als „Nicht zugeordnet“ oder „Ohne ID“ und bleiben aus dem Jellyfin-Abgleich heraus. Remux ist
ausgeschlossen, denn `LibraryRemuxer` braucht die Originalsprache.

**Vorarbeit:** Viele Stellen fragen `== Movie ? … : …`. Ein dritter Wert fiele dort still in den Serienzweig. Vor dem neuen Wert wird deshalb
jede davon ein `switch`, der Unbekanntes ablehnt. Der Wert kommt ans Ende des Enums, weil `settings.json` ihn als Zahl speichert.

## 7. Grenzfälle

### 7.1 Prüfung beim Speichern

| Fall | Verhalten |
|---|---|
| Name leer oder doppelt | Speichern blockiert |
| Ordner doppelt, auch bei verschiedener Art (B2) | Neu: blockiert. Schon vorhanden: nur Warnung |
| Zielordner ineinander, auch innerhalb einer Kategorie (B1) | Neu: blockiert. Schon vorhanden: nur Warnung |
| Zielordner und Eingang ineinander | Blockiert wie heute |
| Ordner außerhalb der Freigaben | Blockiert der Ordnerdialog wie heute |
| Eingang verweist auf gelöschte Kategorie | Blockiert, der Dialog bietet „automatisch“ an |
| Keine oder mehrere Auffangkategorien je Art | Kann in der Oberfläche nicht entstehen; beim Laden gewinnt die erste |

„Schon vorhanden: nur Warnung“ folgt dem Muster von `FileRootValidator`: Sonst ließe sich nach dem Update keine Einstellung mehr speichern,
bis der Altbestand umgeräumt ist.

### 7.2 Ändern und Löschen

| Fall | Verhalten |
|---|---|
| **Umbenennen** | Wirkt sofort. Kennung, Links, Eingänge und Verzeichnis bleiben gültig |
| **Ordner dazu oder weg** | Danach „Jetzt einlesen“ anbieten. Entfernte Ordner verschwinden mit dem nächsten Einlesen aus dem Verzeichnis |
| **Sprache oder Vorlagen ändern** | Vorhandene Dateien behalten ihren Namen. Titel werden in neuer Sprache geladen, umbenannt wird nur auf Wunsch je Titel (Plan 01, E6) |
| **Löschen** | Entfernt nur die Einstellung. Der Dialog nennt Anzahl der Titel und die Ordner und sagt: „Es werden keine Dateien gelöscht.“ |
| **Löschen und neu anlegen** | Handzuordnungen und Profile einzelner Titel gelten wieder. Spuren müssen neu gelesen werden |
| **Auffangkategorie löschen** | Erst eine andere derselben Art bestimmen. Die letzte einer Art darf weg, dann meldet der Eingang „kein Zielordner“ |
| **Laufender Auftrag** | Bei aktivem Auftrag `library` oder `inbox` sind Ordner und Löschen gesperrt, Name und Symbol nicht |
| **Auftrag startet im selben Moment** | Unkritisch: Das Einlesen nutzt eine Momentaufnahme, das Einsortieren fertige Pfade. Das nächste Einlesen gleicht aus |
| **Offene Eingangsliste** | Wird vor dem Einsortieren neu geplant. Haken an Dateien, deren Ziel sich geändert hat, fallen weg |

### 7.3 Fehlende Laufwerke

Umgesetzt wird das mit Plan 03, V1 (dort 3.6). Hier steht nur, was es für Kategorien bedeutet: Gesucht wird in allen Kategorien der Art,
gesperrt aber nur, was wirklich betroffen ist.

| Lage | Verhalten |
|---|---|
| Einlesen, Ordner fehlt oder ist plötzlich leer | Wie heute: Bestand bleibt, Hinweis nennt die Kategorie |
| Eingang, laut Verzeichnis liegt der Titel (auch) in dem fehlenden Ordner | **Gesperrt** |
| Eingang, Titelordner auf erreichbarer Platte gefunden und im fehlenden nicht bekannt | Einsortieren |
| Eingang, Titel nirgends gefunden und im fehlenden nicht bekannt | **Prüfen**: „‚Anime‘ ist gerade nicht erreichbar.“ |
| Eingang, der fehlende Ordner wurde nie eingelesen | **Gesperrt** wie heute, denn niemand weiß, was dort liegt |
| Eingang, der Zielordner für den neuen Titel fehlt selbst | **Gesperrt**. Kein Ausweichen in eine andere Kategorie |

### 7.4 Zuordnung

| Fall | Verhalten |
|---|---|
| Anime liegt schon unter „Serien“, die Kategorie „Anime“ kommt später dazu | Neue Folgen gehen weiter zu „Serien“ (Schritt 2). Verschiebt der Nutzer den Ordner und liest neu ein, folgen neue Folgen dorthin |
| Derselbe Titel in zwei Kategorien | Wie heute **Prüfen** mit Auswahl; die Titelseite nennt die Kategorie des anderen |
| Westliche Zeichentrickserie | Genre passt, Sprache nicht: keine Anime-Regel, also „Serien“ |
| Anime-Film | Art Film. Ohne eigene Filmkategorie für Anime kommt er zu „Filme“ |
| „Dokus“ mit Serien **und** Filmen | Zwei Kategorien, denn Jellyfin, Vorlagen und Einlesen unterscheiden beide ebenso |
| Kein TMDb-Treffer | Wie heute **Offen**. Eine feste Kategorie des Eingangs ersetzt keinen Titel |
| Doku ohne Folgennummer im Doku-Serien-Eingang | Wird als Film erkannt, Art passt nicht: **Prüfen** |

## 8. Meilensteine

Jeder Meilenstein ist ein eigenes Release und einzeln nutzbar. Größe wie in Plan 01: S = ein kleiner PR, M = ein größerer, L = mehrere PRs.
Versionsnummern sind Vorschläge und hängen davon ab, was aus Plan 03 vorher kommt.

### K1 – Fundament (v2.6.0) ✅

| Paket | Inhalt | Größe | Stand |
|---|---|---|---|
| 1.1 | `LibraryCategory`, `CategorySet`, Übernahme alter Einstellungen, alte Felder mitschreiben | M | umgesetzt |
| 1.2 | Alle Leser von `Libraries`, `MovieProfile` und `ShowProfile` auf `CategorySet` umstellen, ohne Verhaltensänderung | M | umgesetzt |
| 1.3 | Überlappende und doppelte Zielordner ablehnen, Altbestand warnt (B1, B2) | S | umgesetzt |
| 1.4 | Handzuordnung mit Art, Auffrischen bei Artwechsel, eine Momentaufnahme je Einlesen (B4, B5) | S | umgesetzt |

**Abnahme:** Mit einer `settings.json` aus v2.5.0 liefern Einlesen, Eingang, Umbenennen und Jellyfin-Zuordnung dieselben Ergebnisse wie vorher.
Danach startet v2.5.0 mit denselben Daten und behält Ordner, Profile und Verzeichnis.

**Noch offen:** Der Rückweg ist nur mit Tests am Dateiaufbau belegt (alte Felder in `settings.json`, Schreiben ohne die Spalte `kind`). Mit
einer laufenden v2.5.0 im Docker ist er vor dem Release von Hand zu prüfen (Abschnitt 9).

**Abweichungen vom Entwurf:**

- `LibraryCategory` kennt vorerst nur `Id`, `Name`, `Kind`, `Folders`, `Profile` und `IsDefault`. `Icon` und `Color` kommen mit K2, `Naming` und
  `TitleLanguage` mit K3, `Rules` mit K4. Vorher hätten sie keine Wirkung, und neue Felder in der Datei brauchen keine Übernahme.
- Altbestand mit überlappenden Ordnern warnt nicht nur: Das Einlesen ordnet jeden Titel genau einem Ordner zu, dem innersten. Ist derselbe
  Ordner für Serien und Filme eingetragen, gilt der erste Eintrag, und das Einlesen meldet es.

### K2 – Kategorien verwalten (v2.7.0) ✅

| Paket | Inhalt | Größe | Stand |
|---|---|---|---|
| 2.1 | Editor und Dialog in den Einstellungen: anlegen, ändern, sortieren, löschen, „Ordner in eigene Kategorie“; Profil je Kategorie | L | umgesetzt |
| 2.2 | Bibliothek, Titelseite und Navigation nach Kategorie | M | umgesetzt |
| 2.3 | Kategorie im Eingang sehen und wählen; „Prüfen“, wenn mehrere ohne Regel in Frage kommen (3.4, Schritt 6) | M | umgesetzt |
| 2.4 | Zielordner in der Systemprüfung (fehlt, schreibgeschützt), Jellyfin-Pfade gruppiert. Speicherwarnungen ergänzt Plan 03, V3 | S | umgesetzt |

**Abnahme:** Der Nutzer legt „Anime“ mit eigenem Ordner und Profil an, ohne eine Datei von Hand zu bearbeiten. Nach dem Einlesen stehen die
Titel dort und werden gegen das Anime-Profil geprüft. Löschen entfernt keine Datei.

**Noch offen:** Der Auto-Fix-Test mit echtem MKVToolNix (`AutoFix_FollowsTheProfileOfTheCategory`) ist geschrieben, aber noch nicht gelaufen. Er
läuft mit `docker build -f tests/Dockerfile .` Die Oberfläche ist mit bUnit geprüft, im Browser noch nicht angesehen.

**Abweichungen vom Entwurf:**

- Die allerletzte Kategorie lässt sich nicht löschen. Ganz ohne sähe `settings.json` aus wie eine aus v2.5.0, und beim nächsten Laden entstünden
  „Serien“ und „Filme“ neu.
- Das Profil steht offen im Dialog. Der eingeklappte Bereich „Abweichend von den Vorgaben“ lohnt erst mit Vorlagen und Sprache (K3). Die
  Starthilfen „Anime“ und „Dokus“ beim Anlegen füllen vor allem Regeln vor und kommen deshalb mit K4.
- Wer im Eingang eine Kategorie wählt, legt den Titel auch dann dort an, wenn er schon in einer anderen liegt. Die Datei steht dann auf
  „Prüfen“ mit dem Hinweis auf den zweiten Ordner.
- Nach einer Wahl von Hand fragt der Eingang nur noch wegen leerer Ordner der gewählten Kategorie nach dem Laufwerk. Sonst hielte eine neue, noch
  leere Kategorie jeden neuen Titel der anderen auf.

### K3 – Eigene Benennung und Sprache (v2.8.0) ✅

| Paket | Inhalt | Größe | Stand |
|---|---|---|---|
| 3.1 | Vorlagen je Kategorie für Eingang und Umbenennen, mit Vorschau | S | umgesetzt |
| 3.2 | Titelsprache je Kategorie, Auffrischen nach Wechsel (B4) | M | umgesetzt |

**Abnahme:** Dieselbe Serie erhält in zwei Kategorien verschiedene Namen, je nach Vorlage und Sprache. Ohne Abweichung fragt MediaTaqqer TMDb nicht
öfter als heute.

**Noch offen:** Die Oberfläche ist mit bUnit geprüft, im Browser noch nicht angesehen. Der Hinweis zum Einlesen nach einem Sprachwechsel hat
keinen Oberflächentest.

**Abweichungen vom Entwurf:**

- Statt `MarkStale(folder)` merkt sich das Verzeichnis je Titel die geladene Sprache. Das nächste Einlesen lädt jeden erkannten Titel, dessen
  Sprache nicht mehr passt, über seine TMDb-ID neu, ohne ihn neu zu suchen. Das wirkt auch nach einem Wechsel der globalen Sprache, nach dem
  Trennen von Ordnern und nach einer Wiederherstellung, und ein laufendes Einlesen kann nichts davon überschreiben. Einträge aus älteren
  Versionen kennen ihre Sprache noch nicht: Ein globaler Wechsel erreicht sie erst beim regulären Auffrischen (bis zu sieben Tage).
- Bis zum Einlesen benennt *Umbenennen* einen solchen Titel nicht, sonst entstünden Namen in der alten Sprache.
- Der Eingang sucht vorhandene Ordner auch unter dem Titel in der Sprache der Kategorie.
- Hat eine Folge in der Sprache der Kategorie noch keinen Titel, steht die Datei auf „Prüfen“.
- Im eingeklappten Bereich „Abweichend von den Vorgaben“ stehen Vorlagen und Sprache, das Profil bleibt offen im Dialog.

### K4 – Eingang sortiert selbst (v2.9.0) ✅

| Paket | Inhalt | Größe | Stand |
|---|---|---|---|
| 4.1 | Genres aus TMDb, `CategorySelector` mit Regeln und Begründung | M | umgesetzt |
| 4.2 | Feste Kategorie je Eingangsordner | S | umgesetzt |
| 4.3 | Vorlagen „Anime“, „Anime Filme“ und „Dokus“ beim Anlegen | S | umgesetzt |

**Abnahme:** Ein Eingang mit Serie, Anime, Doku und Film wird ohne Tippen richtig verteilt. Eine Anime-Doku steht auf „Prüfen“. Die überwachte
Automatik sortiert nichts ein, was auf „Prüfen“ steht.

**Noch offen:** Die Oberfläche ist mit bUnit geprüft, im Browser noch nicht angesehen. Genres und Originalsprache sind nur gegen den
TMDb-Testbestand geprüft, nicht gegen echte Antworten.

**Abweichungen vom Entwurf:**

- Fehlende Angaben bei TMDb führen nur dann zur Nachfrage, wenn die Regel noch zutreffen könnte. Passt etwa schon die Sprache nicht, ist das
  fehlende Genre egal. Eine leere Genreliste gilt als fehlende Angabe.
- Passt die feste Kategorie nicht (andere Art, noch ohne Ordner oder gelöscht), gilt der übliche Vorschlag nach den Regeln, immer mit
  „Prüfen“.
- Liegt ein Titel in mehreren Ordnern, ist der in der festen Kategorie des Eingangs vorgeschlagen.
- Mit fester Kategorie fragt der Eingang nur wegen leerer Ordner dieser Kategorie nach dem Laufwerk, wie bei einer Wahl von Hand. Ohne sie
  bleibt es wie bisher: Ein neuer, noch leerer Zielordner führt bei neuen Titeln der Art zur Nachfrage, auch wenn eine Regel trifft.
- Beim Löschen einer Kategorie stellt der Editor ihre Eingänge auf „Automatisch“ und sagt das vorher.
- Die Liste im Eingang nennt den Grund auch bei „Sicher“, sobald eine Regel oder die feste Kategorie entschieden hat.
- „In eigene Kategorie“ übernimmt keine Regeln, sonst träfen immer beide Kategorien zu.
- Die Vorlage „Anime Filme“ kommt dazu (E1).

### K5 – Art „Sonstiges“ (v2.10.0, nur bei Bedarf)

| Paket | Inhalt | Größe |
|---|---|---|
| 5.1 | Schemanummer der gesicherten Daten statt der des Programms (B6), Rückweg in `docs/HOSTING.md` ergänzen | S |
| 5.2 | Zweiwertige Abfragen auf `switch` umstellen, ohne Verhaltensänderung | M |
| 5.3 | Art „Sonstiges“ nach Abschnitt 6, `DataSchema` und `configSchemaVersion` auf 2 | L |

**Abnahme:** Ein Ordner mit Urlaubsvideos erscheint mit Größe und Spuren, ohne TMDb-Anfrage und ohne „Nicht zugeordnet“. Die Sicherung vor dem
Update lässt sich mit der Vorversion einspielen.

### Abhängigkeiten

```mermaid
flowchart LR
    V1["Plan 03 V1 Sicher über mehrere Platten"] -. "am besten zuerst" .-> K1["K1 Fundament"]
    K1 --> K2["K2 Verwalten"]
    K2 --> K3["K3 Benennung, Sprache"]
    K2 --> K4["K4 Eingang"]
    K2 --> K5["K5 Sonstiges"]
    K1 --> V2["Plan 03 V2 Verteilen"]
    V1 --> V2
```

V1 aus Plan 03 behebt vorhandene Fehler und kommt am besten zuerst; fachlich nötig ist es nur für 7.3. V2 braucht aus diesem Plan nur K1.
Beide Pläne ändern `ImportPlanner`, deshalb sollten K4 und V2 nicht gleichzeitig offen sein.

## 9. Tests

| Ebene | Inhalt |
|---|---|
| **Core, Unit** | `CategorySet`: Pfad zu Kategorie, ähnliche Namen (`/serien` und `/serien2`), kein Treffer. `CategorySelector`: Tabellentest mit jeder Zeile aus 3.4. Kennung: Umlaute, Sonderzeichen, Gleichheit |
| **Übernahme** | Echte `settings.json` aus v2.5.0 als Testdatei: nur Serien, nur Filme, mehrere Ordner, keine Ordner, eigene Profile. Zweimal laden ergibt dasselbe. Gespeicherte Datei mit dem alten Aufbau lesen: Ordner und Profile stimmen |
| **Prüfung** | Doppelte und verschachtelte Ordner: neu blockiert, unverändert nur Warnung |
| **Verzeichnis** | **Zuerst B1, B2 und B5 nachstellen**, die Tests müssen heute fehlschlagen. Datenbank von Version 2 auf 3 heben. Kategorie löschen, neu anlegen: Handzuordnung und Titelprofil sind wieder da |
| **Eingang** | `ImportFixture` und `TmdbCatalog` um Genres und eine Anime-Kategorie erweitern. Vorhandener Ordner geht vor Regel; fester Eingang; mehrere Treffer; fehlende Genres; fehlende Platte einer fremden Kategorie (7.3); Automatik lässt „Prüfen“ liegen |
| **Benennung, Profile** | `TitleRenamerTests` und `LibraryTracksTests` mit zwei Kategorien gleicher Art |
| **Sicherung** | Sicherung mit alten Einstellungen einspielen, dann laden. K5: Sicherung vor dem Wechsel trägt die alte Schemanummer. `UpdateTests` schreibt an zwei Stellen fest `configSchemaVersion = 1` und wird angepasst |
| **bUnit** | Editor: anlegen, Fehlertext, Löschdialog, Sperre bei laufendem Auftrag. `LibraryPageTests`: Filter und `?category=`, auch mit unbekannter Kennung. `InboxPageTests`: Kategorie anzeigen und wechseln. Navigation folgt gespeicherten Änderungen |
| **Echte Werkzeuge** (`tests/Dockerfile`) | Kategorien ändern keinen Aufruf von MKVToolNix, die bestehenden Tests genügen für K1, K3 und K4. K2: einmal Auto-Fix mit dem Profil einer eigenen Kategorie an einer echten MKV. K5: Einlesen ohne TMDb |
| **Von Hand je Release** | Update von v2.5.0 mit Kopie echter Daten, im Docker zurück auf v2.5.0 und wieder vor |

Bestehende Tests speichern Einstellungen mit `Libraries = […]` und ohne Kategorien. Sie sollen in K1 unverändert bestehen, das belegt die
Übernahme. Eine Ausnahme: `SeveralMatchingFolders_CanBeChosen` (`ImportExecutorTests.cs:318`) trägt den Filmordner zugleich als Serienordner
ein und braucht wegen B2 einen eigenen.

## 10. Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Übernahme verliert Ordner, das Verzeichnis leert sich | Keine Verhaltensänderung in K1, Tests mit echten Dateien, automatische Sicherung vor dem Versionswechsel |
| Rückkehr zu v2.5.0 | Alte Felder werden mitgeschrieben, Test im Docker |
| Anime landet unbemerkt bei Serien | Ohne Regel nachfragen; Grund in der Liste; Automatik nur bei „Sicher“ |
| Zu viele Nachfragen | Nur bei neuen Titeln; Vorlagen mit fertigen Regeln; feste Kategorie je Eingang |
| Genres bei TMDb falsch oder später geändert | Regel gilt nur für neue Titel, danach zählt der Ordner |
| Zwei Einhängepunkte zeigen auf denselben Ordner | Am Pfad nicht erkennbar. Titel erscheinen doppelt und fallen als „gleicher Titel“ auf |
| Funktionsumfang wächst | Zwei Regelangaben, feste Symbole, K5 nur bei Bedarf |
| Plan 02 und 03 ändern dieselbe Stelle | Eine Methode als Übergabepunkt (3.6), Reihenfolge in Abschnitt 8 |

## 11. Entscheidungen

> **Entschieden am 28.12.2026:** Die zusätzlichen Bibliotheken des Nutzers sind Variationen von Film und Serie (`Anime`, `Anime Filme`, `Dokus`). Es gibt keinen eigenen Medientyp „Sonstiges“ ohne TMDb.

| Nr. | Frage | Möglichkeiten | Entscheidung / Stand | Betrifft |
|---|---|---|---|---|
| E1 | Welche weiteren Bibliotheken gibt es heute? | Liste mit Name, Art und Ordnern | **Entschieden:** `Anime` (Serie), `Anime Filme` (Film), `Dokus` (Variation von Serie/Film). Alle sind Varianten von Serie oder Film, nur mit eigenem Namen. | K2, K4 |
| E2 | „Dokus“ mit Serien und Filmen | a) Zwei Kategorien, b) eine gemischte | **Empfehlung a)** übernommen: Serien und Filme bleiben getrennt (Vorlagen, TMDb und Jellyfin trennen ebenso). | K1 |
| E3 | Art „Sonstiges“ ohne TMDb | a) K5 bauen, b) erst bei Bedarf, c) nie | **Entschieden: entfällt / nicht bauen** – alle genutzten Bibliotheken sind Varianten von Film oder Serie. | K5 entfällt |
| E4 | Neuer Titel, andere Kategorie ohne Regel vorhanden | a) Nachfragen, b) still in die Auffangkategorie | Mit K2 wie empfohlen umgesetzt: **a)** | K2 |
| E5 | Fest zugewiesener Eingang | a) Vorrang vor Regeln, b) nur Vorschlag | Mit K4 wie empfohlen umgesetzt: **a)**, ein vorhandener Titelordner geht weiterhin vor | K4 |
| E6 | Mehrere vorhandene Serienordner nach dem Update | a) Eine Kategorie, später von Hand trennen, b) je Ordner eine | Mit K1 wie empfohlen umgesetzt: **a)** | K1 |
| E7 | Titel in andere Kategorie verschieben | a) Von Hand auf der Platte, dann einlesen, b) eigene Funktion | Offen (Empfehlung **a)**) | später |
| E8 | Gleicher Titel in zwei Kategorien | a) Weiter als Dublette melden, b) erlauben und schweigen | Mit K2 wie empfohlen umgesetzt: **a)** | K2 |
| E9 | Titelsprache für Anime | a) Deutsch wie sonst, b) Original oder Englisch | Mit K3 wie empfohlen umgesetzt: **a)** als Vorgabe, je Kategorie änderbar | K3 |
| E10 | Navigation | a) Eintrag je Kategorie, b) nur Filter auf der Seite | Mit K2 wie empfohlen umgesetzt: **a)** ab zwei Kategorien | K2 |
| E11 | Farbe je Kategorie | a) Symbol und Farbe, b) nur Symbol | Mit K2 wie empfohlen umgesetzt: **a)** | K2 |
