# 🎬 MediaTaqqer – Blazor Rewrite Plan (v3)

> Neubau des WinForms-Filemanagers als moderne Blazor Server App zur Vorbereitung von Film- & Seriendateien für Jellyfin.

---

## 1. Technologie-Stack

| Komponente | Technologie | Begründung |
|---|---|---|
| **Frontend** | Blazor Server (.NET 11) | Voller Dateisystem-Zugriff, kein WASM-Overhead, läuft lokal |
| **UI-Framework** | [MudBlazor](https://mudblazor.com) | Material Design, Drag&Drop, Dialoge, Snackbars, Dark Mode |
| **MKV-Operationen** | `mkvpropedit` + `mkvmerge` + `mkvinfo` (MKVToolNix CLI) | Sicherer als direktes Binär-Editing, bereits installiert |
| **Metadaten MP4** | ExifTool CLI | MP4-Datum und Tags bearbeiten |
| **Metadaten allg.** | TagLibSharp (NuGet) | Titel-Tags für alle Videoformate |
| **Web Scraping** | HtmlAgilityPack | Episode-Listen von wunschliste.de |
| **Film-API** | TMDb-API über eigenen `TmdbClient` | Episodenlisten, Filminfos, Poster (kostenlos) |
| **JSON** | System.Text.Json | Einstellungen, Caching, mkvmerge JSON-Output |
| **Prozesse** | `System.Diagnostics.Process` | MKVToolNix, ExifTool |

> [!NOTE]
> **Entfernt gegenüber dem alten Projekt:**
> - ❌ NEbml (direkte MKV-Binärmanipulation) → ersetzt durch `mkvpropedit`
> - ❌ Zwischenformat (`Serie; 01 ~ 001. Titel`) → direkt Jellyfin-Format
> - ❌ Text-to-Speech → kein Bezug zum Kernzweck
> - ❌ Shell32 COM / DSOFile → nicht mehr benötigt

---

## 2. Architektur-Übersicht

```mermaid
graph TD
    subgraph "Blazor Server App"
        UI["🖥️ Razor Pages<br/>(MudBlazor)"]

        subgraph "Services"
            FS["FileService<br/>Scan, Move, Rename"]
            MS["MetadataService<br/>Tags lesen/schreiben"]
            MKV["MkvToolService<br/>mkvpropedit, mkvmerge,<br/>mkvinfo Wrapper"]
            CC["MkvComplianceService<br/>Regeln prüfen & fixen"]
            ES["EpisodeScraperService<br/>wunschliste.de"]
            TS["TMDbService<br/>Serien/Film-Suche"]
            RS["RenameService<br/>Jellyfin-Namenslogik"]
            SS["SettingsService<br/>Persistente Config"]
            US["UndoService<br/>Undo/Redo History"]
        end
    end

    UI --> FS
    UI --> MS
    UI --> MKV
    UI --> CC
    UI --> ES
    UI --> TS
    UI --> RS

    CC --> MKV

    ES -->|"Scraping"| WL["🌐 wunschliste.de"]
    TS -->|"REST API"| TMDB["🎬 TMDb API"]
    MS -->|"CLI"| ET["ExifTool"]
    MS -->|"NuGet"| TL["TagLibSharp"]
    MKV -->|"CLI"| MP["mkvpropedit"]
    MKV -->|"CLI"| MM["mkvmerge"]
    MKV -->|"CLI JSON"| MI["mkvinfo / mkvmerge -J"]
```

---

## 3. Projekt-Struktur

```
MediaTaqqer/
├── MediaTaqqer.sln
├── PLAN.md                            # ← Dieses Dokument
├── src/
│   └── MediaTaqqer/
│       ├── Program.cs
│       ├── MediaTaqqer.csproj
│       ├── appsettings.json
│       │
│       ├── Models/
│       │   ├── MediaFile.cs               # Datei (Pfad, Typ, Größe)
│       │   ├── Episode.cs                 # Episodenname + Nummer
│       │   ├── RenameJob.cs               # Vorher/Nachher + Status
│       │   ├── SeriesProfile.cs           # Serien-Config (Name, Staffel, Typ)
│       │   ├── MkvTrackInfo.cs            # MKV Track-Daten (Sprache, Codec, Flags)
│       │   ├── MkvFileInfo.cs             # Gesamtinfos einer MKV-Datei
│       │   ├── ComplianceRule.cs          # ⭐ Compliance-Regel Definition
│       │   ├── ComplianceResult.cs        # ⭐ Prüfergebnis pro Datei
│       │   └── AppSettings.cs             # Persistente Einstellungen
│       │
│       ├── Services/
│       │   ├── FileService.cs             # Ordner scannen, Dateien verschieben
│       │   ├── MetadataService.cs         # TagLib + ExifTool Wrapper
│       │   ├── MkvToolService.cs          # ⭐ MKVToolNix CLI Wrapper
│       │   ├── MkvComplianceService.cs    # ⭐ Compliance-Check & Auto-Fix
│       │   ├── EpisodeScraperService.cs   # wunschliste.de Scraping
│       │   ├── TMDbService.cs             # TMDb API Client
│       │   ├── RenameService.cs           # Jellyfin-Benennungslogik
│       │   ├── SettingsService.cs         # JSON-Config laden/speichern
│       │   ├── UndoService.cs             # Undo/Redo für Dateiops
│       │   └── NotificationService.cs     # Toast-Benachrichtigungen
│       │
│       ├── Components/
│       │   ├── Layout/
│       │   │   ├── MainLayout.razor       # Sidebar + AppBar
│       │   │   └── NavMenu.razor          # Navigation
│       │   │
│       │   ├── Pages/
│       │   │   ├── Dashboard.razor        # Startseite
│       │   │   ├── SeriesRename.razor     # ⭐ Serien/Filme umbenennen
│       │   │   ├── EpisodeList.razor      # Episodenlisten erstellen
│       │   │   ├── MkvEditor.razor        # ⭐ MKV Track-Editor
│       │   │   ├── MkvCompliance.razor    # ⭐ MKV Compliance-Check (NEU)
│       │   │   ├── MetadataEditor.razor   # Datum/Titel bearbeiten
│       │   │   ├── FolderPacker.razor     # Ordner zusammenpacken
│       │   │   ├── QuickTools.razor       # GoPro, Name→Titel
│       │   │   └── Settings.razor         # Einstellungen
│       │   │
│       │   └── Shared/
│       │       ├── FileListPanel.razor    # Dateiliste (wiederverwendbar)
│       │       ├── EpisodeListPanel.razor # Episodenliste (wiederverwendbar)
│       │       ├── FolderPicker.razor     # Ordner-Auswahl
│       │       ├── RenamePreview.razor    # Vorschau-Tabelle
│       │       └── ProgressTracker.razor  # Fortschrittsanzeige
│       │
│       └── wwwroot/
│           ├── css/
│           └── favicon.ico
```

---

## 4. Seiten & Features

### 4.1 📊 Dashboard (`Dashboard.razor`)
- Schnellzugriff-Kacheln zu allen Funktionen
- Letzte Aktivitäten (zuletzt bearbeitete Ordner)

### 4.2 ⭐ Serien umbenennen (`SeriesRename.razor`) — Kernfunktion

> Kombiniert `createlist` + `txtlisttotitle` + `seriestojellyfin` in **einem einzigen Workflow**.
> Benennt **direkt ins Jellyfin-Format** um — kein Zwischenformat mehr.

```mermaid
flowchart LR
    A["📂 Ordner<br/>wählen"] --> B["📋 Episodenliste<br/>laden"]
    B --> C["🔗 Dateien ↔<br/>Episoden zuordnen"]
    C --> D["👁️ Vorschau<br/>prüfen"]
    D --> E["✅ Umbenennen"]
```

**Layout — Drei Bereiche:**

```
┌─────────────────────────────────────────────────────────┐
│ Serienname: [Breaking Bad     🔍]  Staffel: [01]       │
│ Typ: ○ Serie  ○ Film  ○ Doku     Format: .mkv          │
├───────────────────────┬─────────────────────────────────┤
│   📁 DATEIEN          │   📋 EPISODENNAMEN              │
│                       │                                 │
│  ☰ breaking_bad_101   │  ☰ 1. Pilot                    │
│  ☰ breaking_bad_102   │  ☰ 2. Cat's in the Bag...      │
│  ☰ breaking_bad_103   │  ☰ 3. ...And the Bag's in the  │
│                       │                                 │
│  [Drag & Drop]        │  [Drag & Drop / Bearbeiten]     │
├───────────────────────┴─────────────────────────────────┤
│ VORSCHAU                                                │
│ # │ Aktuell               → Neu                    │ ✅ │
│ 1 │ breaking_bad_101.mkv  → Breaking Bad S01E01... │ OK │
│ 2 │ breaking_bad_102.mkv  → Breaking Bad S01E02... │ OK │
│ 3 │ breaking_bad_103.mkv  → Breaking Bad S01E03... │ OK │
│                                                         │
│                              [▶ Umbenennen]  [↩ Undo]   │
└─────────────────────────────────────────────────────────┘
```

**Jellyfin-Namensformat (Zielformat):**
```
Serien:  {SeriesName} S{SS}E{EEE} {EpisodeTitle}.{ext}
         Breaking Bad S01E001 Pilot.mkv

Filme:   {FilmTitle} ({Jahr}).{ext}
         Inception (2010).mkv

Dokus:   {DokuName} S{SS}E{EEE} {EpisodeTitle}.{ext}
         (wie Serien, gleiche Jellyfin-Konvention)
```

**Features:**
- Drag & Drop Sortierung beider Listen
- TMDb-Autocomplete beim Seriennamen → Episodenliste automatisch laden
- Zusammenfassen (Fusion) für Doppelfolgen → `S01E001-E002` (offizieller Jellyfin-Standard)
- **Begleitdateien automatisch mit umbenennen (Companion / Sidecar Files)**: Externe Untertitel (`.ger.forced.srt`, `.srt`), `.nfo` oder Vorschaubilder (`-thumb.jpg`) werden synchron zum Video umbenannt, damit Jellyfin sie nicht verliert
- **Smart Scene-Parser**: Automatisches Erkennen von Staffel/Episode aus typischen Scene-/Web-Dateinamen (z.B. `Name.S01E02.1080p.BluRay.x264...` filtert Tags heraus)
- Live-Vorschau bei jeder Änderung
- Farbcodierung: ✅ OK, ⚠️ Warnung, ❌ Konflikt
- Undo nach dem Umbenennen
- **Staffelordner automatisch erstellen** (`Season 01/`)

### 4.3 📋 Episodenlisten (`EpisodeList.razor`)

Drei Quellen für Episodennamen:

| Quelle | Vorgehen |
|---|---|
| 🎬 **TMDb** (empfohlen) | Serie suchen → Staffel wählen → Liste automatisch |
| 🌐 **wunschliste.de** | URL eingeben → HTML scrapen (wie bisher) |
| ✍️ **Manuell** | Eintippen, Paste aus Clipboard |

- Episodenliste bearbeiten (sortieren, löschen, umbenennen, zusammenfassen)
- Export als `.txt` (Kompatibilität)
- Direkt in SeriesRename übergeben

### 4.4 ⭐ MKV-Editor (`MkvEditor.razor`)

> Bearbeitung von MKV-Track-Eigenschaften über `mkvpropedit` und `mkvmerge`.

```mermaid
flowchart TD
    A["📂 MKV-Datei(en)<br/>auswählen"] --> B["mkvmerge -J<br/>JSON-Infos lesen"]
    B --> C["🖥️ Track-Tabelle<br/>anzeigen"]
    C --> D["✏️ Änderungen<br/>vornehmen"]
    D --> E["👁️ Vorschau der<br/>mkvpropedit Befehle"]
    E --> F["▶ Ausführen"]
```

**Track-Tabelle pro Datei:**

```
┌──────────────────────────────────────────────────────────────┐
│ 📄 Breaking Bad S01E01 Pilot.mkv                            │
├────┬──────────┬──────────┬────────┬─────────┬───────┬───────┤
│ ID │ Typ      │ Codec    │ Sprache│ Name    │Default│Forced │
├────┼──────────┼──────────┼────────┼─────────┼───────┼───────┤
│ 0  │ 🎬 Video │ H.265    │ und    │         │  ☑    │  ☐    │
│ 1  │ 🔊 Audio │ AAC 5.1  │ [ger▾] │ Deutsch │  ☑    │  ☐    │
│ 2  │ 🔊 Audio │ AAC 2.0  │ [eng▾] │ English │  ☐    │  ☐    │
│ 3  │ 💬 Sub   │ SRT      │ [ger▾] │ Deutsch │  ☑    │  ☐    │
│ 4  │ 💬 Sub   │ SRT      │ [eng▾] │ English │  ☐    │  ☐    │
│ 5  │ 💬 Sub   │ SRT      │ [ger▾] │ Forced  │  ☐    │  ☑    │
├────┴──────────┴──────────┴────────┴─────────┴───────┴───────┤
│ [🗑️ Track 5 entfernen]  [➕ Untertitel hinzufügen]          │
└──────────────────────────────────────────────────────────────┘
```

| Funktion | Tool | Beschreibung |
|---|---|---|
| **Track-Infos auslesen** | `mkvmerge -J` | JSON-Output parsen, alle Tracks anzeigen |
| **Sprache ändern** | `mkvpropedit` | Sprach-Tag pro Track setzen (`ger`, `eng`, etc.) |
| **Track-Name setzen** | `mkvpropedit` | z.B. "Deutsch", "English", "Kommentar" |
| **Default-Flag** | `mkvpropedit` | Welcher Audio/Sub-Track ist Standard |
| **Forced-Flag** | `mkvpropedit` | Forced Subtitles markieren |
| **SDH / Commentary Flags** | `mkvpropedit` | `flag-hearing-impaired` und `flag-commentary` für Jellyfin-Barrierefreiheit |
| **Track entfernen** | `mkvmerge` | Track rausstrippen (erfordert Remux) |
| **Untertitel einbetten** | `mkvmerge` | Externe `.srt` direkt als Track in MKV muxen |
| **Titel setzen** | `mkvpropedit` | Datei-Titel in MKV-Header |

**Batch-Modus:**
- Gleiche Änderungen auf **mehrere MKV-Dateien** anwenden
- z.B. "Setze bei allen Dateien Track 2 auf `ger` und Default"
- Fortschrittsbalken für Batch-Operationen

> [!TIP]
> **Spätere Erweiterungen** (nicht in v1):
> - Chapter-Editor (Kapitel bearbeiten/importieren)
> - Attachments verwalten (Fonts, Cover)
> - Track-Reihenfolge ändern
> - Audio/Video Codec-Informationen detailliert anzeigen
> - Untertitel extrahieren/hinzufügen aus externen Dateien

### 4.5 ⭐ MKV Compliance-Check (`MkvCompliance.razor`) — NEU

> Massenprüfung: "Sind die Track-Einstellungen aller MKV-Dateien korrekt?" — und automatisches Fixen.

**Anwendungsfälle:**
- Prüfe ob bei allen Dateien der **German Forced Untertitel als Default-Sub** gesetzt ist
- Prüfe ob bei allen Dateien **German Audio als Default-Audio** gesetzt ist
- Prüfe ob Tracks korrekte **Sprachbezeichnungen** haben
- Kombiniere mehrere Regeln in einem Durchlauf

**Workflow:**

```mermaid
flowchart LR
    A["📂 Ordner wählen<br/>(rekursiv)"] --> B["📏 Regeln<br/>konfigurieren"]
    B --> C["🔍 Scan<br/>alle MKVs prüfen"]
    C --> D["📊 Ergebnis-<br/>tabelle"]
    D --> E["🔧 Auto-Fix<br/>Verstöße beheben"]
```

**Regel-Konfiguration (einstellbar, Presets speicherbar):**

```
┌─────────────────────────────────────────────────────────────┐
│ 📏 COMPLIANCE-REGELN                                        │
│                                                             │
│ ☑ Default-Audio:                                            │
│   Sprache: [ger ▾]  Track muss: [Default ▾]                │
│                                                             │
│ ☑ Default-Untertitel:                                       │
│   Sprache: [ger ▾]  Flag: [Forced ▾]  Track muss: [Default ▾]│
│                                                             │
│ ☐ Forced-Untertitel vorhanden:                              │
│   Sprache: [ger ▾]  Es muss ein Forced-Sub existieren       │
│                                                             │
│ ☐ Kein Default-Sub (nur Forced):                            │
│   Nur der Forced-Track darf Default sein                    │
│                                                             │
│ [＋ Eigene Regel]  [💾 Als Preset speichern]  [📂 Preset laden]│
│                                                             │
│                              [🔍 Scan starten]              │
└─────────────────────────────────────────────────────────────┘
```

**Ergebnis-Tabelle:**

```
┌─────────────────────────────────────────────────────────────┐
│ 📊 SCAN-ERGEBNIS: 47 Dateien geprüft                       │
│ ✅ 39 OK  │  ❌ 8 Verstöße                                   │
│                                                             │
│ [Filter: ○ Alle  ● Nur Verstöße  ○ Nur OK]                 │
├──────────────────────────┬──────────┬───────────────────────┤
│ Datei                    │ Status   │ Problem               │
├──────────────────────────┼──────────┼───────────────────────┤
│ BB S01E03 ...And the...  │ ❌       │ Kein Forced-Sub als   │
│                          │          │ Default gesetzt       │
│ BB S01E07 A No-Rough...  │ ❌       │ Default-Audio ist eng │
│                          │          │ statt ger             │
│ BB S01E12 Phoenix.mkv    │ ❌       │ Forced-Sub fehlt      │
│                          │          │ komplett              │
├──────────────────────────┴──────────┴───────────────────────┤
│ [🔧 Alle behebbaren Verstöße auto-fixen] (6 von 8 fixbar)  │
│ [📋 Report exportieren]                                     │
└─────────────────────────────────────────────────────────────┘
```

**Compliance-Regeln im Detail:**

| Regel-Typ | Beschreibung | Auto-fixbar? |
|---|---|---|
| **Default-Audio prüfen** | Ein Audio-Track mit Sprache X muss Default sein | ✅ Ja |
| **Default-Sub prüfen** | Ein Sub-Track mit Sprache X + Forced muss Default sein | ✅ Ja |
| **Forced-Sub existiert** | Es muss ein Forced-Sub in Sprache X vorhanden sein | ❌ Nein (fehlt) |
| **Kein unerwünschter Default** | Nur bestimmte Tracks dürfen Default sein | ✅ Ja |
| **Sprache gesetzt** | Alle Tracks müssen eine Sprache haben (nicht "und") | ⚠️ Teilweise |
| **Track-Name vorhanden** | Audio/Sub-Tracks sollten einen Namen haben | ✅ Ja (auto-generiert) |

**Presets (Speicherbar in Settings):**

Beispiel-Preset "Mein Standard":
```json
{
  "name": "Mein Standard",
  "rules": [
    { "type": "DefaultAudio", "language": "ger" },
    { "type": "DefaultSubtitle", "language": "ger", "mustBeForced": true },
    { "type": "NoUndefinedLanguage" }
  ]
}
```

### 4.6 🏷️ Metadaten-Editor (`MetadataEditor.razor`)

| Tab | Funktion |
|---|---|
| **Datum ändern** | DatePicker + TimePicker, +1min sequenziell |
| **Titel setzen** | Dateiname → Titel-Tag (TagLib) |
| **Titel entfernen** | Alle Titel-Tags löschen |
| **Info anzeigen** | Metadaten-Tabelle (nur lesen) |

- ExifTool-Pfad konfigurierbar (nicht hardcoded!)
- Trockenlauf-Modus (zeigt was geändert würde)
- Fortschrittsbalken

### 4.7 📦 Ordner packen (`FolderPacker.razor`)

Zwei Betriebsmodi:
1. **Staffelordner packen** (wie altes `SeriesFolderPacker`):
   - Multi-Select Quellordner (Episoden- / Release-Unterordner, Übergeordneter Staffelordner)
   - Alle Videodateien flach in Zielordner zusammenführen
   - Nicht-Video-Dateien optional in Unterordner `trash/` auslagern oder mitkopieren
   - Automatisches Löschen leerer Quellordner nach Erfolg
2. **Jellyfin Movie Folder Packer (NEU)**:
   - Erstellt für jeden Film einen eigenen Unterordner nach Jellyfin-Standard:
     `Filme/Inception (2010)/Inception (2010).mkv`
   - Verschiebt passende Sidecar-Dateien (`.srt`, `.nfo`, Poster) direkt mit in den Filmordner
- Vorschau aller Ordner- und Datei-Aktionen
- Fortschrittsbalken & Dateigrößen-Anzeige

### 4.8 🔧 Schnellwerkzeuge (`QuickTools.razor`)

- **GoPro Umbenennung** — Ordner → Basisname → Vorschau → Start
- **MKVToolNix GUI starten** — Konfigurierbarer Pfad

### 4.9 ⚙️ Einstellungen (`Settings.razor`)

| Einstellung | Default | Beschreibung |
|---|---|---|
| **TMDb API Key** | — | Für automatische Episodenlisten |
| **TMDb Sprache** | `de-DE` | Sprache für Episodennamen |
| **ExifTool Pfad** | `./tools/exiftool.exe` | Pfad zur Executable |
| **MKVToolNix Pfad** | `C:\Program Files\MKVToolNix\` | Ordner mit mkvpropedit, mkvmerge etc. |
| **Standard-Dateityp** | `.mkv` | Bevorzugter Filter |
| **Jellyfin-Format** | `{Series} S{Season}E{Episode} {Title}` | Anpassbar |
| **Dark Mode** | An | UI-Theme |
| **Umlaut-Ersetzung** | Aus | ä→ae, ö→oe, ü→ue |
| **Staffelordner erstellen** | An | Automatisch `Season XX/` Ordner |
| **Compliance-Presets** | Mein Standard | Gespeicherte Regelsets |

---

## 5. Quality-of-Life Features 🚀

| Feature | Beschreibung |
|---|---|
| 🔄 **Undo/Redo** | Jede Datei-Op in History, Ctrl+Z zum Rückgängigmachen |
| 👁️ **Live-Vorschau** | Jede Aktion zeigt `Vorher → Nachher` Vorschau |
| 🎬 **TMDb-Integration** | Serie suchen → Episodenliste, Poster, Filminfos |
| 📊 **Batch-Fortschritt** | Fortschrittsbalken + Abbruch + Zusammenfassung |
| 📂 **Drag & Drop** | Listen per D&D sortieren (MudBlazor DropZone) |
| 🔍 **Smart-Matching** | Auto-Zuordnung Dateien ↔ Episoden per Nummer |
| 💾 **Projekt-Speicherung** | Aktuelle Zuordnung speichern & später fortsetzen |
| 🌗 **Dark Mode** | Standard an, Theme-Switcher in der AppBar |
| ⌨️ **Keyboard Shortcuts** | Ctrl+Z, Ctrl+Enter, F5 |
| 📋 **Befehlsvorschau** | MKV-Editor zeigt die mkvpropedit-Befehle vor Ausführung |
| ✅ **Compliance-Check** | Regelbasierte Massenprüfung + Auto-Fix für MKV-Tracks |
| 💾 **Compliance-Presets** | Regelsets speichern und laden |
| 📎 **Sidecar-Sync** | Externe Untertitel (.srt) & .nfo synchron mit Video umbenennen |
| 🧹 **Scene-Title-Cleaner** | Entfernt Release-Tags (`1080p`, `x264`, `AMZN`...) automatisch |
| 📁 **Nativer Folder-Picker** | Komfortable lokale Ordnerauswahl (Windows Dialog & Breadcrumb-Browser) |
| 🎬 **Jellyfin Movie Packer** | Automatische Einzelordner-Struktur für Filme |

---

## 6. Services — Technisches Design

### 6.1 `MkvToolService`

Der zentrale Service für alle MKVToolNix-Interaktionen:

```csharp
public class MkvToolService
{
    private readonly string _mkvmergePath;   // Aus Settings
    private readonly string _mkvpropeditPath;

    // === LESEN ===

    /// mkvmerge -J → JSON mit allen Track-Infos
    Task<MkvFileInfo> GetFileInfoAsync(string filePath);

    // === SCHREIBEN (mkvpropedit, kein Remux nötig) ===

    /// Track-Sprache ändern
    Task SetTrackLanguageAsync(string file, int trackId, string lang);

    /// Track-Name setzen
    Task SetTrackNameAsync(string file, int trackId, string name);

    /// Default-Flag setzen/entfernen
    Task SetDefaultTrackAsync(string file, int trackId, bool isDefault);

    /// Forced-Flag setzen/entfernen
    Task SetForcedTrackAsync(string file, int trackId, bool isForced);

    /// Datei-Titel setzen
    Task SetFileTitleAsync(string file, string title);

    /// Mehrere Properties auf einmal (ein mkvpropedit-Aufruf)
    Task ApplyBatchEditsAsync(string file, IEnumerable<TrackEdit> edits);

    // === SCHREIBEN (mkvmerge, Remux nötig) ===

    /// Tracks entfernen (erfordert Remux)
    Task RemoveTracksAsync(string file, IEnumerable<int> trackIds);

    // === BATCH ===

    /// Gleiche Edits auf mehrere Dateien anwenden
    Task<BatchResult> ApplyToMultipleAsync(
        IEnumerable<string> files,
        IEnumerable<TrackEdit> edits,
        IProgress<int> progress,
        CancellationToken ct);
}
```

### 6.2 `MkvComplianceService`

Prüft MKV-Dateien gegen konfigurierbare Regeln und fixt Verstöße automatisch:

```csharp
public class MkvComplianceService
{
    private readonly MkvToolService _mkvTool;

    /// Alle MKVs in einem Ordner gegen Regeln prüfen
    Task<ComplianceScanResult> ScanAsync(
        string folderPath,
        IEnumerable<ComplianceRule> rules,
        bool recursive,
        IProgress<ScanProgress> progress,
        CancellationToken ct);

    /// Alle auto-fixbaren Verstöße beheben
    Task<FixResult> AutoFixAsync(
        IEnumerable<ComplianceViolation> violations,
        IProgress<int> progress,
        CancellationToken ct);

    /// Prüft eine einzelne Datei
    Task<FileComplianceResult> CheckFileAsync(
        string filePath,
        IEnumerable<ComplianceRule> rules);
}
```

**Datenmodelle:**

```csharp
// === Kern-Modelle ===

public record MkvFileInfo
{
    public string FileName { get; init; }
    public string Title { get; init; }
    public TimeSpan Duration { get; init; }
    public List<MkvTrack> Tracks { get; init; }
}

public record MkvTrack
{
    public int Id { get; init; }
    public TrackType Type { get; init; }      // Video, Audio, Subtitles
    public string Codec { get; init; }         // H.265, AAC, SRT...
    public string Language { get; init; }      // ger, eng, jpn...
    public string? Name { get; init; }         // "Deutsch", "English"
    public bool IsDefault { get; init; }
    public bool IsForced { get; init; }
    public bool IsHearingImpaired { get; init; } // SDH Untertitel
    public bool IsCommentary { get; init; }      // Audiokommentar
    public string? Properties { get; init; }   // Zusatzinfos (Channels, Resolution)
}

public enum TrackType { Video, Audio, Subtitles }

public record TrackEdit
{
    public int TrackId { get; init; }
    public string Property { get; init; }  // "language", "name", "flag-default"...
    public string Value { get; init; }
}

// === Compliance-Modelle ===

public record ComplianceRule
{
    public ComplianceRuleType Type { get; init; }
    public TrackType? TrackType { get; init; }     // Audio, Subtitles
    public string? Language { get; init; }          // "ger", "eng"
    public bool? MustBeDefault { get; init; }
    public bool? MustBeForced { get; init; }
    public string? Description { get; init; }      // Menschenlesbare Beschreibung
}

public enum ComplianceRuleType
{
    DefaultAudio,            // Audio-Track mit Sprache X muss Default sein
    DefaultSubtitle,         // Sub-Track mit Sprache X (+ optional Forced) muss Default sein
    ForcedSubExists,         // Forced-Sub in Sprache X muss existieren
    NoUndefinedLanguage,     // Keine Tracks mit Sprache "und" (undefined)
    TrackNameRequired,       // Audio/Sub-Tracks müssen einen Namen haben
    OnlyForcedSubDefault     // Nur Forced-Sub darf Default sein (kein Full-Sub)
}

public record ComplianceViolation
{
    public string FilePath { get; init; }
    public ComplianceRule Rule { get; init; }
    public string Description { get; init; }       // "Default-Audio ist 'eng' statt 'ger'"
    public bool IsAutoFixable { get; init; }
    public IEnumerable<TrackEdit>? FixEdits { get; init; }  // Vorgeschlagene Fixes
}

public record ComplianceScanResult
{
    public int TotalFiles { get; init; }
    public int PassedFiles { get; init; }
    public int FailedFiles { get; init; }
    public List<FileComplianceResult> Results { get; init; }
}

public record FileComplianceResult
{
    public string FilePath { get; init; }
    public bool Passed { get; init; }
    public List<ComplianceViolation> Violations { get; init; }
}

public record CompliancePreset
{
    public string Name { get; init; }
    public List<ComplianceRule> Rules { get; init; }
}
```

---

## 7. Implementierungsreihenfolge

### Phase 1 — Grundgerüst *(~1 Tag)* ✅
- [x] Blazor Server Projekt + MudBlazor Setup
- [x] MainLayout mit Sidebar-Navigation (Dark Mode)
- [x] `SettingsService` + Settings-Seite
- [x] `FileService` (Ordner scannen, Dateien auflisten)
- [x] Dashboard mit Schnellzugriff-Kacheln

### Phase 2 — Serien umbenennen *(~2-3 Tage)* ✅
- [x] `EpisodeScraperService` (wunschliste.de)
- [x] `RenameService` (Jellyfin-Namenslogik)
- [x] `SeriesRename.razor` mit Zwei-Panel-Layout
- [x] Live-Vorschau (`RenamePreviewTable`)
- [x] `EpisodeList.razor` Standalone-Seite
- [x] Sidecar-Sync & Smart Scene-Parser
- [x] Listen-Neuordnung (Hoch/Runter/Ans Ende/Fusion)
- [x] Unit-Tests (11 Tests erfolgreich)

### Phase 3 — MKV-Editor & Compliance *(~2-3 Tage)* ✅
- [x] `MkvToolService` (mkvmerge -J, mkvpropedit Wrapper mit UTF-8 & JSON)
- [x] `MkvEditor.razor` mit Track-Tabelle
- [x] Sprache, Name, Flags (Default, Forced, SDH, Kommentar) bearbeiten
- [x] Befehlsvorschau vor Ausführung
- [x] `MkvComplianceService` (Regelengine für German Audio & German Forced Sub)
- [x] `MkvCompliance.razor` (Scan-Übersicht & 1-Klick Auto-Fix)
- [x] Compliance-Presets & Regel-Konfigurator
- [x] Unit-Tests für MKV-Parsing & Compliance-Engine (16 Tests erfolgreich)

### Phase 4 — Metadaten & Tools *(~1-2 Tage)* ✅
- [x] `MetadataService` (TagLibSharp + ExifTool + mkvpropedit Zeitstempel)
- [x] `MetadataEditor.razor` (Sequenzielle Datumsanpassung + Titel-Tags)
- [x] `FolderPackerService` & `FolderPacker.razor` (Staffelordner packen mit Multi-Select & Jellyfin Movie Packer)
- [x] `GoProRenameService` & `QuickTools.razor` (GoPro-Sequenzierung & MKVToolNix Launcher)
- [x] Unit-Tests für FolderPacker und GoPro-Renamer (18 Tests erfolgreich)

### Phase 5 — QoL & Polish *(~1 Tag)* ✅
- [x] TMDb-Integration (`TMDbService` & `TmdbSearchDialog`)
- [x] `UndoService` (Undo/Redo Stack & AppBar Integration)
- [x] Keyboard Shortcuts (Strg+Z für Undo, Strg+Enter für Ausführen)
- [x] Smart-Matching & Smart-Sort (`AutoMatchFilesToEpisodes`, `SmartSortFiles`)
- [x] Unit-Tests für TMDb-, Undo- und Rename-Dienste (26 Tests erfolgreich)

### Phase 6 — Server-Hosting, Cross-Platform & In-App Update-/Rollback-System (Ausblick)

**Infrastruktur (bereits umgesetzt):**
- [x] GitHub Actions CI (`.github/workflows/ci.yml`): Build & Test auf `ubuntu-latest` und `windows-latest`
- [x] Release-Workflow (`.github/workflows/release.yml`): Archive für `linux-x64`/`win-x64`, `checksums.txt`, `release-manifest.json`, GitHub Release, Docker-Image auf ghcr.io
- [x] `Dockerfile` / `.dockerignore` (MKVToolNix + ExifTool im Image, Volumes `/data` und `/media`)
- [x] Dependabot (`nuget`, `github-actions`, `docker`) und Pull-Request-Template

**Umgesetzt mit v2.5.0** (Anleitung: [docs/HOSTING.md](docs/HOSTING.md)). Die Abschnitte 6.1 bis 6.3 sind der ursprüngliche Entwurf, davon weicht die Umsetzung an einigen Stellen ab:
- [x] Sicherungen als ZIP mit Einstellungen, Profilen und Datenbank statt nur der Einstellungen, täglich und vor jedem Versionswechsel
- [x] Schema-Version als Konstante `AppInfo.DataSchema`, abgeglichen mit `release-manifest.json`
- [x] Suche nach neuen Versionen, Laden mit SHA-256-Prüfung, Umschalten von `current`, Rückkehr zu vorhandenen Versionen
- [x] Seite „Version & Sicherung“ mit Changelog
- [x] Neustart über den Dienst (Exit-Code 75) statt eines eigenen Update-Helpers
- [x] In Docker Hinweis auf das neue Image; kein Zugriff auf den Docker-Socket

#### 6.1 Hosting-Modell (beidseitig)

**a) Nativ (systemd unter Linux / Windows Service unter Windows)**

```
<install-root>/
├── releases/
│   ├── v1.3.0/          ← entpacktes Release-Archiv
│   └── v1.4.0/
├── current → releases/v1.4.0   (Symlink bzw. Junction unter Windows)
└── data/                ← persistent, versionsunabhängig (settings.json, Backups, Presets)
```

- Der Dienst startet immer aus `current/`; die Einstellungen liegen ausschließlich in `data/` (konfigurierbar, analog zu `/data` im Container).
- Ein Versionswechsel entpackt das Archiv nach `releases/vX.Y.Z`, schaltet den `current`-Link um und startet den Dienst neu. Rollback = Link auf eine ältere, noch vorhandene Version zurücksetzen.
- Da sich die laufende Anwendung nicht selbst austauschen kann, übernimmt ein kleiner Update-Helper (Shell-Skript / PowerShell) das Umschalten und den Neustart (`systemctl restart` bzw. `Restart-Service`).
- Es werden die letzten N Releases (Standard: 3) vorgehalten; ältere werden bereinigt.

**b) Docker**

- Image: `ghcr.io/<owner>/mediataqqer:<version>` sowie `:latest`.
- Volumes: `/data` (Einstellungen) und `/media` (Medienbibliothek); Port `8080`.
- Update/Rollback über **Image-Tag-Wechsel** (z. B. `docker compose` mit gepinntem Tag) oder automatisch via **Watchtower**; alternativ ein Docker-Socket-Agent, den die App für den Tag-Wechsel anstößt (nur opt-in, da Socket-Zugriff sicherheitskritisch ist).
- MKVToolNix und ExifTool sind im Image enthalten; die Tool-Pfade bleiben über `SettingsService` konfigurierbar.

#### 6.2 In-App Versionsverwaltung (`UpdateService` + UI-Menü)

- `UpdateService` (Scoped/Singleton) fragt die GitHub Releases API ab (`/repos/<owner>/MediaTaqqer/releases`) und nutzt dafür `IHttpClientFactory`.
- Anzeige: installierte Version, verfügbare Versionen, Changelog je Release (Release-Body aus `CHANGELOG.md`).
- Update installieren: Archiv und `release-manifest.json` laden, SHA256 gegen Manifest/`checksums.txt` prüfen, entpacken, Helper-Umschaltung (nativ) bzw. Hinweis/Agent-Aufruf (Docker).
- **Ein-Klick-Rollback** auf jede lokal vorhandene oder erneut herunterladbare ältere Version.
- Langlaufende Schritte folgen den Projektregeln: `CancellationToken`, `IProgress<T>`, deaktivierte Buttons, `ISnackbar`-Feedback.

#### 6.3 Breaking-Change-Schutz & Einstellungs-Backups

- `AppSettings.ConfigSchemaVersion` beschreibt das Schema der gespeicherten Einstellungen; `SettingsService` migriert beim Laden aufwärts.
- `release-manifest.json` enthält pro Release `configSchemaVersion` (die Schema-Version dieses Releases) sowie `minConfigSchemaVersion` (kleinste Schema-Version, die dieses Release direkt lesen bzw. automatisch migrieren kann).

```json
{
  "version": "1.4.0",
  "publishedAt": "2026-11-20T12:00:00Z",
  "configSchemaVersion": 1,
  "minConfigSchemaVersion": 1,
  "assets": [
    { "fileName": "MediaTaqqer-v1.4.0-linux-x64.tar.gz", "sha256": "…" },
    { "fileName": "MediaTaqqer-v1.4.0-win-x64.zip", "sha256": "…" }
  ]
}
```

- **Prüfregel:**
  - **Update (Vorwärts):** Erlaubt, wenn `aktuelle ConfigSchemaVersion >= target.minConfigSchemaVersion`.
  - **Rollback (Rückwärts):** Direkt erlaubt, wenn `target.configSchemaVersion == aktuelle ConfigSchemaVersion`. Falls die aktuelle Version bereits eine höhere Schema-Version nutzt (`target.configSchemaVersion < aktuelle ConfigSchemaVersion`), ist ein Rollback nur mit automatischer Wiederherstellung des passenden Einstellungs-Backups (`settings.vX.Y.Z.bak.json`) möglich; andernfalls blockiert die UI mit einer erklärenden Meldung.
- **Automatisches Backup:** Vor jedem Versionswechsel wird `settings.vX.Y.Z.bak.json` (X.Y.Z = bisherige Version) im Datenverzeichnis angelegt. Bei Fehlern oder einem bewusst erlaubten Downgrade kann es wiederhergestellt werden.
- Die Schema-Version wird bei jedem inkompatiblen Settings-Umbau erhöht und im `CHANGELOG.md` als Breaking Change vermerkt.

---

### Version 2

Der Plan für die weitere Entwicklung ab v1.4.0 steht in [docs/plans/01-version-2.md](docs/plans/01-version-2.md). Phase 6 geht dort in die Meilensteine M1 und M6 auf.

---

## 8. Vergleich Alt vs. Neu

| Altes Programm | MediaTaqqer (Blazor) |
|---|---|
| WinForms, .NET Framework 4.8 | Blazor Server, .NET 11 |
| 8+ separate Fenster | Eine App mit Navigation |
| Zwischenformat nötig | Direkt Jellyfin-Format |
| NEbml (fragiles Binär-Editing) | mkvpropedit (robust, offiziell) |
| Kein MKV-Track-Editor | ⭐ Integrierter MKV-Editor |
| Keine Massenprüfung | ⭐ Compliance-Check + Auto-Fix |
| Kein Undo | Undo/Redo System |
| Blinde Ausführung | Live-Vorschau überall |
| Hardcoded Pfade | Konfigurierbare Einstellungen |
| Nur wunschliste.de | + TMDb API |
| Auf/Ab Buttons | Drag & Drop |
| Keine Fehlermeldungen | Toast-Benachrichtigungen |
| Kein Dark Mode | Dark Mode Standard |
| Keine Fortschrittsanzeige | Fortschrittsbalken + Abbruch |
| Manuell Staffelordner | Automatische Erstellung |

---

> [!IMPORTANT]
> **Voraussetzungen:**
> - .NET 11 SDK
> - MKVToolNix installiert (für `mkvpropedit`, `mkvmerge`, `mkvinfo`)
> - ExifTool (optional, für MP4-Metadaten)
> - TMDb API Key (optional, kostenlos auf [themoviedb.org](https://www.themoviedb.org/settings/api))

