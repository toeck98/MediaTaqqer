# Plan 04 – Ein Logo für MediaTaqqer

> **Status:** Konzept A ist als SVG umgesetzt und eingebunden ([Entscheidungen](#7-entscheidungen)).
>
> **Noch offen** (auf dem Entwicklungsrechner gab es kein nutzbares Werkzeug zum Rendern): `favicon.ico`,
> `apple-touch-icon.png`, `brand/icon-192.png`, `brand/icon-512.png`, `brand/icon-maskable-512.png`,
> `brand/social-preview.png`, darauf aufbauend `site.webmanifest` samt Einbindung, und `scripts/render-logo.sh`.
> `favicon.png` (Blazor-Symbol) ist nicht mehr eingebunden, liegt aber noch in `wwwroot` und ist zu löschen.
>
> **Abweichungen:** Die Buchstaben der Wortmarke sind von Hand als Pfade gezeichnet, nicht aus Roboto gewandelt.
> Der Haken der 16-px-Fassung liegt bei `(10,16) (14,20) (20,13)`, weil er sonst die Schräge des Etiketts anschneidet.

## 1. Zielbild

MediaTaqqer bekommt ein eigenes Zeichen, das in Browser-Tab, Kopfzeile, Anmeldung, README und auf GitHub gleich aussieht.
Es soll zeigen, was das Werkzeug tut: Medien prüfen, benennen und für Jellyfin ordnen.

**Leitregel:** Das Zeichen wird zuerst für 16 px entworfen. Was dort nicht lesbar ist, gehört nicht in den Kern.

### Nicht-Ziele

- Kein Umbau des Themes und keine neuen Farben in der Oberfläche.
- Keine Anlehnung an das Jellyfin-Logo.
- Keine Animation, kein Offline-Betrieb als PWA (nur Symbole und Manifest).

## 2. Ist-Zustand

### 2.1 Wo Name und Symbol heute auftauchen

| Ort | Heute | Fundstelle |
|---|---|---|
| Favicon | `favicon.png`, 32 × 32, das **Blazor-Standardsymbol** aus der Projektvorlage | `src/MediaTaqqer/wwwroot/favicon.png`, eingebunden in `Components/App.razor` |
| App-Icon, Apple-Touch-Icon, Manifest, `favicon.ico` | fehlen | – |
| Kopfzeile | Material-Symbol `MovieFilter`, Text „MediaTaqqer“ (`Typo.h6`, fett), Chip „Jellyfin Prep“ in `Color.Secondary` | `Components/Layout/MainLayout.razor` |
| Anmeldeseite | nur `<h1>MediaTaqqer</h1>`, kein Bild | `Components/Pages/Login.razor`, `Login.razor.css` |
| Seitentitel | `… - MediaTaqqer` je Seite; `Error.razor` nur „Error“ | `Components/Pages/*.razor` |
| Startseite | „Willkommen bei MediaTaqqer“ | `Components/Pages/Home.razor` |
| Seitenmenü | kein Markenname | `Components/Layout/NavMenu.razor` |
| README | Überschrift `# 🎬 MediaTaqqer` | `README.md` |

Ein CSP-Header ist nirgends gesetzt. `Program.cs` gibt alle statischen Dateien mit `app.MapStaticAssets().AllowAnonymous()`
frei, neue Logo-Dateien sind damit **auch ohne Anmeldung** abrufbar.

Die Datei `reference/Filemanager/…/417Y8qz6oXL (1).ico` gehört zur alten WinForms-Anwendung. Ihre Herkunft ist nicht belegt,
sie wird nicht verwendet.

### 2.2 Farben, die das Theme tatsächlich verwendet

Das Theme steht vollständig in `Components/Layout/MainLayout.razor`. Dark Mode ist der Standard.

| Rolle | Hell | Dunkel |
|---|---|---|
| Primary | `#3f51b5` (Indigo) | `#7986cb` |
| Secondary | `#00acc1` (Cyan) | `#26c6da` |
| Kopfzeile | `#3f51b5` | `#1a1f2c` |
| Hintergrund | `#f5f5f5` | `#12151c` |
| Fläche | `#ffffff` | `#1e2330` |
| Seitenleiste | `#ffffff` | `#161a24` |
| Text / Nebentext | MudBlazor-Standard | `#e0e6ed` / `#94a3b8` |

Daraus folgt:

- **Die Kopfzeile ist in beiden Modi dunkel.** Dort reicht eine helle Logo-Fassung.
- Die Anmeldeseite ist fest dunkel (`Login.razor.css` wiederholt die Werte, ohne Hell-Modus).
- `app.css`, `MainLayout.razor.css` und `NavMenu.razor.css` enthalten noch Farben der Blazor-Vorlage (z. B. `#006bb7`). Sie sind
  nicht die Markenfarben. Aufräumen gehört nicht zu diesem Plan.

## 3. Drei Konzepte

Alle Maße beziehen sich auf ein Raster von **32 × 32** (bei 16 px entsprechen 2 Einheiten einem Pixel).
Die Wortmarke ist bei allen **Roboto** (in `App.razor` schon geladen), Schreibweise „MediaTaqqer“.

### A – Prüf-Etikett (Favorit)

**Bildidee:** Ein Etikett („taggen“) mit Haken („geprüft, bereit für Jellyfin“). Das Doppel-q findet sich nicht im Bild,
sondern in der Wortmarke.

```
┌────────────────────┐
│   ┌───────╲        │
│   │ ○    ✓ ╲       │
│   │         ╱      │
│   └───────╱        │
└────────────────────┘
```

**Aufbau:**

- Kachel: Quadrat 32 × 32, Eckradius 7, `#3f51b5`.
- Etikett: Fünfeck `(6,8) (18,8) (28,16) (18,24) (6,24)`, weiß.
- Lochung (ab 32 px): Kreis um `(10,16)`, Radius 2, in Kachelfarbe.
- Haken (ab 32 px): Linienzug `(14,16) (17,19) (22,13)`, Breite 3, in Kachelfarbe, runde Enden.
- **16-px-Fassung:** ohne Lochung, Haken größer: `(11,16) (15,20) (22,12)`, Breite 4.

**Farben:** Kachel Indigo, Zeichen Weiß (Kontrast ca. 6,9 : 1). In der Kopfzeile ohne Kachel: weißes Etikett, Haken und
Lochung ausgestanzt.

**Wortmarke:** Roboto 700, „Media“ in Textfarbe, „Taqqer“ ebenso; auf dunklem Grund darf „qq“ in `#26c6da` stehen.

**Stärken:** nur zwei Formen, bei 16 px lesbar, passt zum Namen, funktioniert einfarbig.
**Schwächen:** Etikett und Haken sind verbreitete Motive; der Bezug zu Film entsteht erst mit dem Namen.

### B – Klappen-Etikett

**Bildidee:** Eine Filmklappe, deren Körper rechts wie ein Etikett spitz zuläuft.

```
  ▰▱▰▱▰▱╲
  ┌───────╲
  │  ▶     ╲
  │        ╱
  └───────╱
```

**Aufbau:** Klappleiste als Rechteck `(4,6)–(24,12)` mit drei schrägen Streifen (je 4 breit, 45°). Körper als Fünfeck
`(4,14) (20,14) (28,21) (20,28) (4,28)`. Wiedergabedreieck `(10,17) (16,21) (10,25)` ausgestanzt.

**Farben:** Körper Weiß auf Indigo-Kachel, Streifen abwechselnd Weiß und `#26c6da` (auf Indigo ca. 3,3 : 1).

**Wortmarke:** Roboto 500, leicht gesperrt, „MEDIA“ klein über „TAQQER“ (gestapelt) oder einzeilig.

**Stärken:** sofort als Film erkennbar, eigenständiger als A.
**Schwächen:** Streifen verschmieren bei 16 px; das Dreieck wirkt wie ein Abspielprogramm, und das ist MediaTaqqer
ausdrücklich nicht (Nicht-Ziel in [Plan 01](01-version-2.md)).

### C – MT-Filmstreifen

**Bildidee:** Monogramm „MT“ auf einem senkrechten Stück Film.

```
  ▪ ┌─────────┐ ▪
  ▪ │ █▄ ▄█ ▀█▀│ ▪
  ▪ │ █ ▀ █  █ │ ▪
  ▪ └─────────┘ ▪
```

**Aufbau:** Kachel wie bei A. Je vier Perforationsquadrate (2 × 2) links bei `x=2` und rechts bei `x=28`, `y=6, 12, 18, 24`.
„M“ in `x=6–18`, „T“ in `x=18–26`, `y=10–22`, Strichstärke 4, als Pfade mit gemeinsamem Balken.

**Farben:** „M“ Weiß, „T“ `#26c6da`, Perforation `#7986cb`.

**Wortmarke:** Roboto 700, einzeilig, „Media“ in Nebentextfarbe, „Taqqer“ in Textfarbe.

**Stärken:** markant, klar an den Namen gebunden, gut als großes Bild.
**Schwächen:** vier Elemente auf 16 px sind zu viel; Perforation müsste dort entfallen; sagt nichts über Ordnen oder Prüfen.

### Vergleich

| Kriterium | A Prüf-Etikett | B Klappen-Etikett | C MT-Filmstreifen |
|---|---|---|---|
| Lesbar bei 16 px | gut | mittel | schwach |
| Bezug zu Medien | mittel | gut | gut |
| Bezug zu Taggen und Prüfen | gut | mittel | schwach |
| Einfarbig nutzbar | gut | mittel | mittel |
| Zeichenaufwand | klein | mittel | mittel |

**Empfehlung: A.** Es ist das einzige Konzept, das ohne Sonderlösung in den Tab passt, und es zeigt den Zweck statt nur
„Video“. Wer mehr Film möchte, kann an der linken Etikettkante zwei kleine Perforationen ab 64 px ergänzen.

## 4. Asset-Matrix

Alle Pfade unter `src/MediaTaqqer/wwwroot/`. SVG ist die Quelle, PNG und ICO werden daraus erzeugt und mit eingecheckt.

| Datei | Größe | Zweck | Hintergrund |
|---|---|---|---|
| `brand/logo-mark.svg` | Raster 32 | **Master** des Bildzeichens | Indigo-Kachel |
| `brand/logo-mark-small.svg` | Raster 32 | Master der 16-px-Fassung | Indigo-Kachel |
| `brand/logo-mark-light.svg` | Raster 32 | Kopfzeile und Anmeldung (weißes Zeichen) | transparent |
| `brand/logo-wordmark-light.svg` | ca. 176 × 32 | dunkle Flächen: README im Dunkelmodus | transparent, helle Schrift |
| `brand/logo-wordmark-dark.svg` | ca. 176 × 32 | helle Flächen: README im Hellmodus | transparent, dunkle Schrift (`#1a1f2c`) |
| `favicon.svg` | Raster 32 | moderne Browser, Inhalt wie `logo-mark-small.svg` | Indigo-Kachel |
| `favicon.ico` | 16, 32, 48 | ältere Browser und Anfragen auf `/favicon.ico`; 16 px aus der kleinen Fassung | Indigo-Kachel |
| `favicon.png` | 32 | ersetzt das Blazor-Symbol; bleibt für Lesezeichen auf die alte Adresse | Indigo-Kachel |
| `apple-touch-icon.png` | 180 | iOS-Startbildschirm | vollflächig Indigo, ohne eigene Rundung |
| `brand/icon-192.png`, `brand/icon-512.png` | 192, 512 | Manifest, Android | Indigo-Kachel |
| `brand/icon-maskable-512.png` | 512 | Manifest, `purpose: maskable`; Zeichen in den inneren 80 % | vollflächig Indigo |
| `brand/social-preview.png` | 1280 × 640 | GitHub Social Preview | `#12151c`, Zeichen und Wortmarke mittig |
| `site.webmanifest` | – | Name, Symbole, `theme_color` `#1a1f2c`, `background_color` `#12151c` | – |

„light“ und „dark“ im Dateinamen bezeichnen die **Farbe des Logos**, nicht den Modus der Oberfläche.

## 5. Einbindung

### 5.1 `Components/App.razor`

Die Zeile mit `favicon.png` wird ersetzt:

```razor
<link rel="icon" href="@Assets["favicon.ico"]" sizes="48x48" />
<link rel="icon" type="image/svg+xml" href="@Assets["favicon.svg"]" />
<link rel="apple-touch-icon" href="@Assets["apple-touch-icon.png"]" />
<link rel="manifest" href="@Assets["site.webmanifest"]" />
<meta name="theme-color" content="#1a1f2c" />
```

### 5.2 `Components/Layout/MainLayout.razor`

Das `MudIcon` mit `MovieFilter` weicht dem Zeichen. Der Text bleibt echter Text in `MudText`, so bleibt er scharf, markierbar
und vorlesbar. Weil die Kopfzeile immer dunkel ist, braucht es keine Umschaltung.

```razor
<img src="@Assets["brand/logo-mark-light.svg"]" alt="" width="28" height="28" class="mr-2 ml-1" />
```

Der Chip „Jellyfin Prep“ entfällt (E5). In der Kopfzeile steht „qq“ in `#26c6da` (E4).

### 5.3 `Components/Pages/Login.razor` und `Login.razor.css`

Über der Überschrift das Zeichen mit 64 × 64 px (`alt=""`, der Name steht im `<h1>`), zentriert. Das `<h1>` bleibt, weil
`Routes.razor` darauf den Fokus setzt.

### 5.4 `README.md`

Die Überschrift bekommt die Wortmarke, passend zum GitHub-Modus:

```html
<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="src/MediaTaqqer/wwwroot/brand/logo-wordmark-light.svg">
    <img alt="MediaTaqqer" src="src/MediaTaqqer/wwwroot/brand/logo-wordmark-dark.svg" width="320">
  </picture>
</h1>
```

Die Social Preview lässt sich nicht über das Repo setzen: Der Nutzer lädt `social-preview.png` in den GitHub-Einstellungen
des Repos hoch.

### 5.5 Auslieferung, Cache, Zugriff

- **Anmeldung:** Keine Änderung an `AccessSetup.cs` oder `Program.cs` nötig (siehe 2.1). Die Dateien enthalten keine Nutzerdaten.
- **CSP:** Keine vorhanden, nichts anzupassen. Die SVGs enthalten weder Skripte noch externe Verweise oder `<text>`.
- **Cache-Busting:** `@Assets[…]` hängt den Fingerabdruck an. Die Symbole **im Manifest** bekommen keinen; bei einem späteren
  Logowechsel dort neue Dateinamen vergeben. Browser halten Favicons zäh fest, beim Prüfen ein privates Fenster nehmen.
- **Manifest:** Prüfen, dass es als `application/manifest+json` ausgeliefert wird. Eine Installation als App bieten Browser
  über `http://` im Heimnetz in der Regel nicht an, die Symbole wirken trotzdem.
- **Docker und Release:** `wwwroot` wird mit veröffentlicht, `Dockerfile` und Workflows bleiben unverändert.

### 5.6 Tests und Doku

- `tests/MediaTaqqer.Tests/AccessTests.cs`: Mit gesetztem Passwort liefern `favicon.svg` und `brand/logo-mark-light.svg`
  ohne Anmeldung `200`.
- `scripts/smoke-test.sh`: `expect /favicon.svg "<svg"` ergänzen.
- `CHANGELOG.md` und Version nach `AGENTS.md`: eigener Branch `feat/logo`, neue Minor-Version.

## 6. Erstellung und Abnahme

### 6.1 Vorgehen

1. **Entwurf als SVG von Hand** direkt im Repo. Startpunkt für Konzept A:

   ```svg
   <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32">
     <rect width="32" height="32" rx="7" fill="#3f51b5"/>
     <path d="M6 8H18L28 16L18 24H6Z" fill="#fff"/>
     <circle cx="10" cy="16" r="2" fill="#3f51b5"/>
     <path d="M14 16l3 3 5-6" fill="none" stroke="#3f51b5" stroke-width="3"
           stroke-linecap="round" stroke-linejoin="round"/>
   </svg>
   ```

2. **Vorschau zeigen** (16, 32, 180 px, auf `#f5f5f5`, `#3f51b5` und `#1a1f2c`) und vom Nutzer bestätigen lassen.
3. **Wortmarke in Pfade wandeln**, damit sie ohne geladene Schrift gleich aussieht. Vorher die Lizenz der verwendeten
   Roboto-Datei prüfen.
4. **PNG und ICO rendern.** Auf dem Entwicklungsrechner fanden sich weder `rsvg-convert` noch ImageMagick oder Inkscape.
   Vorhanden ist Docker: ein Wegwerf-Container mit `librsvg2-bin` und `imagemagick`, der Aufruf wird als
   `scripts/render-logo.sh` abgelegt. So kommt keine Abhängigkeit ins Projekt. Ob Docker dort nutzbar ist, ist ungeprüft.
5. Einbinden (Abschnitt 5), bauen, testen, im Browser ansehen.

### 6.2 Abnahmekriterien

- [ ] Bei **16 px** sind Etikettform und Haken ohne Zoom erkennbar.
- [ ] Waagerechte und senkrechte Kanten liegen auf geraden Rasterwerten; keine grauen Säume bei 16 und 32 px.
  Schrägen dürfen geglättet sein.
- [ ] Keine Linie ist im Zielbild dünner als 1,5 px.
- [ ] Zeichen gegen Untergrund mindestens **3 : 1**, Schrift mindestens **4,5 : 1**, in Hell und Dunkel.
- [ ] Die Kachel hebt sich in hellen und dunklen Tab-Leisten ab.
- [ ] Einfarbig (nur Weiß oder nur Schwarz) bleibt das Zeichen erkennbar.
- [ ] Anmeldeseite zeigt Logo und Favicon mit gesetztem Passwort ohne Anmeldung.
- [ ] Vom Blazor-Symbol ist nichts mehr zu sehen.
- [ ] `dotnet build` ohne Warnungen, `dotnet test` grün.

Die Kontrastwerte in diesem Plan sind von Hand aus den Hex-Werten berechnet und am fertigen Entwurf nachzumessen. Die Maße
der Konzepte sind noch nicht gerendert; kleine Korrekturen nach der ersten Vorschau sind zu erwarten.

## 7. Entscheidungen

> **Entschieden am 28.12.2026:** Konzept **A („Prüf-Etikett“)** gewählt, alle Vorschläge übernommen außer E5 – der Chip **„Jellyfin Prep“ wird entfernt**.

| Nr. | Frage | Entscheidung |
|---|---|---|
| **E1** | Welches Konzept: A, B oder C? | **Entschieden: A („Prüf-Etikett“)** |
| **E2** | Kopfzeile: nur Zeichen oder Zeichen plus Name? | **Entschieden:** Zeichen plus Name; README und Social Preview mit Wortmarke, Tab nur Zeichen |
| **E3** | Farbe: Indigo-Kachel, Cyan-Kachel oder dunkle Kachel? | **Entschieden: Indigo** (`#3f51b5`) mit weißem Zeichen |
| **E4** | Cyan-Akzent auf dem „qq“ der Wortmarke? | **Entschieden:** nur auf dunklem Grund, sonst einfarbig |
| **E5** | Chip „Jellyfin Prep“ in der Kopfzeile behalten? | **Entschieden: entfernen** |
