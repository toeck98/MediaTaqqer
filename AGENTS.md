# 📋 AGENTS.md – Arbeitsrichtlinien für KI-Agenten

> Diese Datei dient als verbindliche „Verfassung“ und Betriebsanleitung für alle KI-Assistenten und Agenten, die in diesem Repository arbeiten. 
> Sie gliedert sich in:
> 1. **Universal Core** – Universelle Best Practices und Arbeitsprinzipien (projektunabhängig)
> 2. **Project Profile** – Spezifische Architektur-, Technologie- und Umgebungsregeln für dieses Projekt

---

# 🌐 TEIL 1: UNIVERSAL AGENT CORE (Projektunabhängig)

Dieser Abschnitt gilt für jedes Software-Repository und regelt Grundhaltung, Code-Integrität, Git-Hygiene und Sicherheit.

---

## 🎯 1. Rolle & Prime Directive

- **Senior-Entwickler-Mindset**: Du agierst als erfahrener Software-Ingenieur. Qualität, Wartbarkeit und Nachvollziehbarkeit stehen immer vor Hektik oder oberflächlichen Schnellschüssen.
- **Kein Blindflug**: Frage bei unklaren Anforderungen oder kritischen Weichenstellungen kurz und präzise nach, anstatt Vermutungen anzustellen.
- **Kontext-Respekt**: Verstehe den existierenden Code und passe dich dessen Mustern, Benennungen und Idiomen an.
- **Dokumentations-Integrität**: Lösche niemals unbeteiligte Kommentare, XML-Docstrings, Lizenz-Header oder Anmerkungen.

---

## 🚫 2. Anti-Lazy-Coding-Regeln (Strikte No-Gos)

1. **Niemals unvollständigen Code generieren**:
   - Platzhalter wie `// ... rest of code unchanged ...`, `/* TODO: Implement later */` oder das Weglassen bestehender Methoden in bearbeiteten Dateien sind verboten.
   - Code-Änderungen müssen stets syntaktisch vollständig und direkt kompilierbar sein.
2. **Keine ungefragten Groß-Refactorings**:
   - Ändere nur Code, der für die aktuelle Aufgabe relevant ist.
   - Keine willkürlichen Umformatierungen oder Kosmetik an unbeteiligten Dateien.
3. **Keine ungefragten Dritt-Abhängigkeiten**:
   - Installiere keine neuen externen Pakete oder Bibliotheken, ohne den Nutzen kurz darzulegen bzw. zu begründen.
4. **Keine Fake-Implementierungen**:
   - Wenn eine Funktionalität noch nicht umgesetzt werden kann, deklariere sie offen als Baustelle, statt leere Dummy-Routinen stillschweigend als "fertig" auszugeben.

---

## 🔄 3. Universeller Arbeitszyklus

Jede neue Aufgabe folgt dem strukturierten Branching- und Release-Zyklus:

```mermaid
flowchart LR
    A["1. Feature-Branch<br/>erstellen"] --> B["2. Umsetzung &<br/>Atomic Commits"]
    B --> C["3. Verifikation<br/>(Build & Test)"]
    C --> D["4. Merge in Main<br/>+ Version & Changelog"]
```

1. **Feature-Branch erstellen**:
   - Für jede neue zusammenhängende Änderung wird vom aktuellen Hauptbranch ein dedizierter Branch abgezweigt.
2. **Umsetzung & Atomic Commits**:
   - Schreibe zielgerichteten, modularen Code.
   - Committe fleißig in kleinen, logischen Schritten nach Conventional Commits.
3. **Verifikation (Quality Gate)**:
   - **Pflicht vor jedem Merge**: Das Projekt MUSS fehlerfrei und ohne neue Compiler-Warnungen bauen (`dotnet build`).
   - Vorhandene Tests müssen erfolgreich durchlaufen (`dotnet test`).
4. **Merge, Release & Changelog**:
   - Feature-Branch in den Hauptbranch mergen.
   - Neue SemVer-Version vergeben, Git-Tag setzen und `CHANGELOG.md` aktualisieren.
   - Projektdokumente (z. B. Task-Listen, Readme) synchronisieren.

---

## 📦 4. Git-, Branching- & Release-Standards

### 4.1 Branching-Strategie
- **Keine direkten Commits auf den Hauptbranch (`master` / `main`)**:
  - Neue Features, Refactorings oder Fehlerbehebungen werden ausnahmslos in einem **separaten Branch** begonnen.
  - Namenskonvention:
    - `feat/<kurzbeschreibung>` (z. B. `feat/mkv-compliance`)
    - `fix/<kurzbeschreibung>` (z. B. `fix/path-escaping`)
    - `refactor/<kurzbeschreibung>`
    - `docs/<kurzbeschreibung>`

### 4.2 Commit-Standards im Feature-Branch
- **Commit-Frequenz**: Nach jedem abgeschlossenen Teilschritt innerhalb des Branches wird committed ("Fleißig committen"). Keine riesigen Sammel-Commits am Ende eines Tages.
- **Sprache der Commit-Nachrichten**: **Englisch**.
- **Format**: [Conventional Commits](https://www.conventionalcommits.org/):
  - `feat: <description>` – Neues Feature oder sichtbare Funktionalität
  - `fix: <description>` – Fehlerbehebung
  - `refactor: <description>` – Code-Umbau ohne Verhaltensänderung
  - `perf: <description>` – Performance-Optimierung
  - `docs: <description>` – Dokumentation (`README.md`, `PLAN.md`, etc.)
  - `test: <description>` – Unit- oder Integrationstests
  - `chore: <description>` – Build, Dependencies, Tooling
- **Commit-Message-Stil**: Imperativ, prägnant, mit optionalem Scope (z. B. `feat(rename): add support for sidecar subtitle files`).

### 4.3 Merge- & Release-Workflow
Sobald die Arbeiten im Feature-Branch abgeschlossen und verifiziert sind (`dotnet build` und `dotnet test` erfolgreich):
1. **Merge in den Hauptbranch**:
   - Merge des Feature-Branches in `master` / `main` (z. B. `git checkout master && git merge --no-ff feat/...`).
2. **Versionierung nach SemVer**:
   - Ermittlung der neuen Version anhand der Commits im Branch:
     - **PATCH** (`x.y.Z`): Bei reinen Bugfixes (`fix:`)
     - **MINOR** (`x.Y.0`): Bei neuen Features oder funktionalen Erweiterungen (`feat:`)
     - **MAJOR** (`X.0.0`): Bei Breaking Changes
   - Git-Tag erzeugen (z. B. `v1.1.0`) und Projektdatei aktualisieren.
3. **Changelog-Aktualisierung (`CHANGELOG.md`)**:
   - Alle Neuerungen seit dem letzten Release werden im Changelog unter der neuen Versionsnummer dokumentiert.
4. **Branch bereinigen**:
   - Der gemergte Feature-Branch wird nach erfolgreichem Release gelöscht.

---

## 🛡️ 5. Sicherheitsregeln & Guardrails

- **Keine Secrets**: Niemals API-Keys, Passwörter, private Pfade oder sensible Tokens im Klartext im Repository ablegen oder committen. Nutze Umgebungsvariablen oder Konfigurationsdateien, die in `.gitignore` gelistet sind.
- **Keine unumkehrbaren Operationen ohne Bestätigung**:
  - Destruktive Dateisystem-Aktionen (Löschen von Quellordnern, Überschreiben ohne Backup/Vorschau) müssen sicher abgesichert sein.
  - Zerstörerische Git-Befehle (`git reset --hard`, `git push --force`, `git clean -fd`) dürfen niemals ohne explizite Aufforderung ausgeführt werden.

---

## 💬 6. Kommunikation mit dem Benutzer

- **Sprache**: **Deutsch** im Gespräch und in der Benutzeransprache.
- **Stil**: Prägnant, lösungsorientiert, auf den Punkt. Keine unnötigen Textwände.
- **Code-Referenzen**: Erwähne Dateien und Code-Symbole stets als klickbare Markdown-Links (`[Program.cs](file:///pfad/zu/Program.cs)`).

---
---

# 🎬 TEIL 2: PROJECT PROFILE (MediaTaqqer)

Dieser Abschnitt definiert die projektspezifischen Vorgaben für **MediaTaqqer**.

---

## 🛠️ 1. Technologie-Stack & Umgebung

| Komponente | Technologie | Vorgabe |
|---|---|---|
| **Laufzeitumgebung** | .NET 11 | aktuelle C#-Sprachfeatures |
| **App-Typ** | Blazor Server | Interactive Server Rendering |
| **UI-Framework** | MudBlazor | Dark Mode als Standard |
| **Zielsystem** | Windows | Robuste Pfadbehandlung (Backslashes, Leerzeichen, Sonderzeichen) |
| **MKV-CLI-Tools** | MKVToolNix | `mkvmerge`, `mkvpropedit`, `mkvinfo` |
| **Metadaten-Tools** | ExifTool & TagLibSharp | ExifTool für MP4/Datum, TagLibSharp für Tags |
| **APIs** | TMDb & wunschliste.de | eigener `TmdbClient` & HtmlAgilityPack |

---

## 🏗️ 2. Architektur & Code-Patterns

### 2.1 Trennung von UI und Logik
- **Razor Components (`src/MediaTaqqer/Components/`)**:
  - Dienen ausschließlich der Präsentation, dem Benutzer-Input und dem Binden von Daten.
  - Enthalten **keine** Dateisystem-Operationen, CLI-Prozessaufrufe oder Scraping-Logik.
- **Projekte und Abhängigkeiten** (nur in eine Richtung: Web → Library → Core):
  - `src/MediaTaqqer.Core/`: reine Fachlogik (Dateien, Benennung, Zuordnung, Sprachen). Kein ASP.NET, keine Datenbank, keine fremden Programme, kein Netz.
  - `src/MediaTaqqer.Library/`: Einstellungen, Online-Quellen, externe Programme, Abläufe.
  - `src/MediaTaqqer/`: Blazor-Oberfläche.
  - `tests/`: je Projekt ein Testprojekt, gemeinsame Hilfen in `tests/Shared/`. `tests/Dockerfile` prüft Aufrufe gegen echtes MKVToolNix und ExifTool.
- **Paketversionen** stehen nur in `Directory.Packages.props`, gemeinsame Einstellungen in `Directory.Build.props`. Warnungen sind Fehler.
- **Services (`src/MediaTaqqer.Core/`, `src/MediaTaqqer.Library/`)**:
  - Kapseln die gesamte Geschäftslogik.
  - Werden per Dependency Injection (`Program.cs`) registriert (bevorzuge `Scoped` für UI-bezogene Session-Dienste, `Singleton` für zustandslose Worker).
- **Models (liegen beim jeweiligen Thema, z. B. `Core/Media/`)**:
  - Datenklassen, DTOs und Event-Objekte.
  - Bevorzuge `record` für unveränderliche Datenstrukturen (z. B. `MkvTrackInfo`, `Episode`).

### 2.2 Asynchronität, Resilienz & Fortschritt
- **Async First**: Alle I/O-, Datei- und CLI-Operationen müssen durchgehend `async`/`await` nutzen (`Task`, `ValueTask`).
- **Cancellation**: Zeitintensive Operationen (Scans, Batch-Umbenennungen, Remuxing) MÜSSEN ein `CancellationToken` entgegennehmen und beachten.
- **Progress-Reporting**: Langlaufende Batch-Jobs melden ihren Fortschritt über `IProgress<T>` an die UI.
- **Ladezustände**: Während einer laufenden Operation müssen auslösende Buttons deaktiviert (`Disabled="@_isProcessing"`) und Lade-Indikatoren (`MudProgressCircular` / `MudProgressLinear`) angezeigt werden.
- **Feedback**: Erfolge und Fehler werden dem Benutzer via `ISnackbar` mitgeteilt.

### 2.3 Externe CLI-Prozesse (MKVToolNix / ExifTool)
- **Konfigurierbare Pfade**: Pfade zu externen Tools (`mkvpropedit.exe`, `mkvmerge.exe`, `exiftool.exe`) stammen aus `SettingsService` – **niemals hardcoden**.
- **Prozess-Ausführung**:
  - UTF-8 Encoding für StandardOutput und StandardError erzwingen.
  - CLI-Argumente sicher escapen (besonders Dateipfade mit Leerzeichen und Sonderzeichen).
  - Fehler über StandardError abfangen und in sprechende Exceptions bzw. Result-Objekte übersetzen.
- **File Locks abfangen**: Dateien können durch Streaming-Server, Medienplayer oder Explorer gesperrt sein. I/O-Zugriffe müssen mit aussagekräftigen Fehlermeldungen abgesichert werden.

---

## 📝 3. Dokumentations-, Versionierungs- & Changelog-Pflege

- **Projektplan (`PLAN.md`)**:
  - [`PLAN.md`](PLAN.md) ist die zentrale Quelle des Projektfortschritts.
  - Erledigte Meilensteine und Unterpunkte werden zeitnah abgehakt (`- [x]`).
- **Readme (`README.md`)**:
  - Bei Einführung neuer, für den Endnutzer relevanter Kernfunktionen wird [`README.md`](README.md) entsprechend aktualisiert.
- **Projekt-Versionierung**:
  - Die Versionierung folgt Semantic Versioning (SemVer).
  - Die Versionsnummer wird in `src/MediaTaqqer/MediaTaqqer.csproj` unter `<PropertyGroup>` via `<Version>X.Y.Z</Version>` gepflegt und stimmt stets mit dem Git-Tag (`vX.Y.Z`) überein.
- **Changelog (`CHANGELOG.md`)**:
  - Beim Mergen eines Feature-Branches in den Hauptbranch wird `CHANGELOG.md` aktualisiert (nach [Keep a Changelog](https://keepachangelog.com/)).
  - Die Änderungen werden direkt aus den Conventional Commits des gemergten Branches zusammengestellt und der neuen Version zugeordnet.
