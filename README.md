# 🎬 MediaTaqqer

MediaTaqqer ist eine moderne Blazor Server App (.NET 11) zur Vorbereitung, Organisation und Qualitätsprüfung von Film- und Seriendateien für **Jellyfin**.

Die Anwendung ersetzt und modernisiert den ursprünglichen WinForms-Dateimanager (zu finden im Ordner `reference/`).

---

## 🚀 Kernfunktionen

- **Serien- & Film-Umbenennung**: Direkte Konvertierung in das offizielle Jellyfin-Format (`S01E01`, Multi-Episodes `S01E01-E02`).
- **Episodenguides**: Scraping von wunschliste.de, TMDb-API-Anbindung sowie manuelle Listen.
- **Sidecar-Sync**: Synchrones Mit-Umbenennen externer Untertitel (`.ger.forced.srt`), `.nfo` und Vorschaubilder.
- **MKV-Editor & Compliance-Check**:
  - Inspektion und Bearbeitung von MKV-Tracks mit `mkvmerge` & `mkvpropedit` (Sprachen, Default/Forced-Flags, SDH, Audiokommentar).
  - Automatisierte Massenprüfung (z.B. *„Ist deutscher Forced-Sub als Default gesetzt?“*) mit 1-Klick Auto-Fix.
- **Dateimanagement**:
  - Jellyfin Movie Folder Packer (automatische Einzelordner pro Film).
  - Konsolidierung von Discs und Staffelordnern.
  - Metadaten- & Zeitstempel-Anpassungen (ExifTool / TagLibSharp).
- **Quality of Life**: Live-Vorschau aller Änderungen, Drag & Drop Sortierung, vollständiges Undo/Redo und Dark Mode (MudBlazor).

---

## 🛠️ Technologie-Stack

- **Plattform**: .NET 11 (Blazor Server mit Interactive Server Rendering)
- **UI-Komponenten**: [MudBlazor](https://mudblazor.com)
- **Externe Tools**: MKVToolNix CLI (`mkvpropedit`, `mkvmerge`, `mkvinfo`), ExifTool
- **APIs & Bibliotheken**: TMDbLib, HtmlAgilityPack, TagLibSharp

---

## 📖 Projektplan & Architektur

Die vollständige Spezifikation, Phasenplanung und das Servicedesign befinden sich in:
👉 [`PLAN.md`](PLAN.md)

---

## 💻 Schnellstart

```bash
# Solution kompilieren
dotnet build

# Anwendung starten
dotnet run --project src/MediaTaqqer/MediaTaqqer.csproj
```

### Docker

MKVToolNix und ExifTool sind im Image enthalten. Einstellungen liegen unter `/data`, die Medien unter `/media`.
`/media` ist im Image bereits freigegeben. Andere Ordner gibst du unter *Einstellungen → Freigaben* frei, nur darauf greift MediaTaqqer zu.

```bash
docker run -d --name mediataqqer -p 8080:8080 \
  -v mediataqqer-data:/data \
  -v /pfad/zu/medien:/media \
  ghcr.io/toeck98/mediataqqer:latest
```

MediaTaqqer hat noch keine Anmeldung. Bitte nur im Heimnetz betreiben und nicht ins Internet freigeben.

### Tests

```bash
dotnet test                              # Unit-Tests
docker build -f tests/Dockerfile .       # Tests mit echtem MKVToolNix und ExifTool
```

---

## 📄 Lizenz

MediaTaqqer steht unter der [MIT-Lizenz](LICENSE).

Ausnahme: Die Dateien mit eigenem Copyright-Hinweis unter `reference/Filemanager/Filemanager/Filemanager/NEbml_easy/` stammen von Oleg Zee und stehen unter den dort genannten Bedingungen (ebenfalls MIT).
