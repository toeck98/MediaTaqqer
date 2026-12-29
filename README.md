<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="src/MediaTaqqer/wwwroot/brand/logo-wordmark-light.svg">
    <img alt="MediaTaqqer" src="src/MediaTaqqer/wwwroot/brand/logo-wordmark-dark.svg" width="320">
  </picture>
</h1>

MediaTaqqer ist eine moderne Blazor Server App (.NET 11) zur Vorbereitung, Organisation und Qualitätsprüfung von Film- und Seriendateien für **Jellyfin**.

Die Anwendung ersetzt und modernisiert den ursprünglichen WinForms-Dateimanager (zu finden im Ordner `reference/`).

---

## 🚀 Kernfunktionen

- **Eingang**: Erkennt neue Filme und Folgen, nennt bei Zweifeln den Grund und sortiert sie nach Bestätigung in die Bibliothek ein.
- **Überwachter Eingang**: Liest Neues auf Wunsch selbst ein, sobald es vollständig ist, und sortiert auf Wunsch zweifelsfrei Erkanntes gleich ein. Beides ist ab Werk aus.
- **Bibliothek**: Zeigt den Bestand mit Postern und Spuren, findet fehlende Folgen und Dubletten und benennt Titel auf Wunsch einheitlich um.
- **Eigene Kategorien**: Teilt die Bibliothek neben Serien und Filmen auch in „Anime“, „Dokus“ oder andere auf, jede mit eigenen Ordnern und eigenem Spurenprofil, auf Wunsch auch mit eigenen Namensvorlagen und eigener Titelsprache. Der Eingang sortiert neue Titel nach Originalsprache und Genre oder nach der festen Kategorie eines Eingangsordners und fragt nach, wenn es nicht eindeutig ist.
- **Mehrere Festplatten**: Jede Kategorie kann Ordner auf verschiedenen Laufwerken haben. Neue Titel verteilt MediaTaqqer nach freiem Speicher, freiem Anteil, der Reihe nach oder nach Rückfrage und hält dabei eine einstellbare Reserve frei. Vorhandene Serien bleiben zusammen.
- **Spuren nach Profil**: Prüft Sprachen und Standardspuren im ganzen Bestand, korrigiert sie gesammelt und schreibt MKV-Dateien auf Wunsch ohne überflüssige Sprachen neu.
- **Jellyfin-Anbindung**: Meldet Jellyfin geänderte Dateien und zeigt, was dort falsch oder gar nicht erkannt wurde.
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
- **Quality of Life**: Live-Vorschau aller Änderungen, Drag & Drop Sortierung und Dark Mode (MudBlazor).
- **Sicherheit**: Zugriff nur auf freigegebene Ordner, dauerhafter Verlauf mit Rückgängig, Papierkorb je Laufwerk und optionales Passwort.
- **Sicherung und Version**: Sichert Einstellungen und Verlauf täglich und vor jedem Versionswechsel, meldet neue Versionen und kann ohne Docker selbst aktualisieren und zurückkehren.
- **Hintergrundaufträge**: Lange Vorgänge laufen weiter, auch wenn der Browser geschlossen wird.

---

## 🛠️ Technologie-Stack

- **Plattform**: .NET 11 (Blazor Server mit Interactive Server Rendering)
- **UI-Komponenten**: [MudBlazor](https://mudblazor.com)
- **Externe Tools**: MKVToolNix CLI (`mkvpropedit`, `mkvmerge`, `mkvinfo`), ExifTool
- **APIs & Bibliotheken**: TMDb-API, HtmlAgilityPack, TagLibSharp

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
docker run -d --name mediataqqer --restart unless-stopped -p 8080:8080 \
  -v mediataqqer-data:/data \
  -v /pfad/zu/medien:/media \
  ghcr.io/toeck98/mediataqqer:latest
```

Eingang und Bibliothek liegen am besten unter derselben Einbindung (hier `/media`). Dann ist Verschieben nur ein Umbenennen, und
Hardlinks sind möglich. Bei getrennten Einbindungen kopiert MediaTaqqer und entfernt die Quelle erst nach der Prüfung.

Uhrzeiten im Verlauf folgen der Zeitzone des Containers, ohne Angabe ist das UTC. Für deutsche Zeit `-e TZ=Europe/Berlin` ergänzen.

`GET /health` antwortet ohne Anmeldung mit `Healthy` oder `Unhealthy`. Das Image nutzt das bereits als `HEALTHCHECK`.

Compose-Datei, Betrieb ohne Docker, Aktualisieren und Sicherungen beschreibt [docs/HOSTING.md](docs/HOSTING.md).

MediaTaqqer fragt einmal am Tag bei GitHub nach neuen Versionen. Das lässt sich unter *Version & Sicherung* abschalten.

### Anmeldung

Ab Werk ist keine Anmeldung nötig. Unter *Einstellungen → Anmeldung* lässt sich ein Passwort festlegen, das dann für alle Seiten gilt.
Auch damit gehört MediaTaqqer ins Heimnetz und nicht ins Internet: Über `http://` geht das Passwort unverschlüsselt durchs Netz.

Passwort vergessen? Lösche `password.json` im Datenordner und starte MediaTaqqer neu. Der Datenordner ist im Container
`/data/MediaTaqqer`, unter Windows `%APPDATA%\MediaTaqqer`, unter Linux `~/.config/MediaTaqqer`.

### Jellyfin und Home Assistant

**Jellyfin:** Lege in Jellyfin unter *Dashboard → API-Schlüssel* einen Schlüssel an und trage ihn mit der Adresse unter
*Einstellungen → Jellyfin* ein. „Verbindung prüfen“ schlägt vor, welcher Ordner in Jellyfin zu welchem Ordner in MediaTaqqer gehört.
Danach meldet MediaTaqqer jede Änderung an der Bibliothek. Geprüft ist das mit Jellyfin 12.4.

**Home Assistant:** Lege eine Automation mit einem Webhook-Auslöser an und trage dessen Adresse unter *Einstellungen → Webhook* ein.
MediaTaqqer schickt nach jedem Auftrag ein JSON wie dieses:

```json
{
  "event": "job_finished",
  "state": "warning",
  "title": "3 Dateien einsortieren",
  "message": "2 Dateien einsortiert.",
  "errors": ["Film.mkv: Die Datei ist gesperrt."],
  "time": "2026-12-24T18:00:00+01:00",
  "app": "MediaTaqqer"
}
```

`state` ist `success`, `warning`, `error` oder `cancelled`. Hat die Überwachung etwas Neues gefunden, das auf deine Entscheidung
wartet, kommt das Ereignis `inbox_ready`, bei einer neuen Version von MediaTaqqer `update_available`. In der Automation steht der Text zum Beispiel unter `{{ trigger.json.message }}`.

### Eingang überwachen

Unter *Einstellungen → Eingang & Bibliothek* lässt sich die Überwachung je Ordner einschalten. MediaTaqqer sieht alle 30 Sekunden nach und liest
Neues ein, wenn sich daran zwei Minuten lang nichts geändert hat und keine angefangenen Downloads (`.part`, `.!qB` usw.) darin liegen.
„Automatisch einsortieren“ verschiebt nur, was zweifelsfrei erkannt wurde. Alles andere wartet auf der Seite *Eingang*.

Ein Download-Programm kann einen fertigen Ordner auch selbst anmelden, dann entfällt die Wartezeit. Den Schlüssel dafür erzeugst du
unter *Einstellungen → Schnittstelle*:

```bash
curl -H "X-Api-Key: SCHLÜSSEL" --data-urlencode "path=/downloads/fertig/Serie.S01" http://mediataqqer:8080/api/inbox
```

Der Pfad darf auch der des anderen Programms sein, gesucht wird der Name am Ende in den Eingangsordnern. Ohne `path` wird alles
eingelesen, was dort liegt.

### Tests

```bash
dotnet test                              # Unit-Tests
docker build -f tests/Dockerfile .       # Tests mit echtem MKVToolNix und ExifTool
```

---

## 📄 Lizenz

MediaTaqqer steht unter der [MIT-Lizenz](LICENSE).

Ausnahme: Die Dateien mit eigenem Copyright-Hinweis unter `reference/Filemanager/Filemanager/Filemanager/NEbml_easy/` stammen von Oleg Zee und stehen unter den dort genannten Bedingungen (ebenfalls MIT).
