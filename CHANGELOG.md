# Changelog

Alle nennenswerten Änderungen an diesem Projekt werden in dieser Datei dokumentiert.

Das Format basiert auf [Keep a Changelog](https://keepachangelog.com/de/1.0.0/),
und dieses Projekt hält sich an [Semantic Versioning](https://semver.org/lang/de/).

---

## [Unreleased]

### Hinzugefügt
- **Eigenes Logo**: Prüf-Etikett als Zeichen in Browser-Tab, Kopfzeile, Anmeldung und README. Es ersetzt das Blazor-Standardsymbol.
- **Eigene Kategorien**: Neben „Serien“ und „Filme“ gibt es auf Wunsch weitere, etwa „Anime“ oder „Dokus“, mit eigenen Ordnern, eigenem Spurenprofil, Symbol und Farbe. Ein vorhandener Ordner lässt sich in den Einstellungen mit einem Klick zur eigenen Kategorie machen. Anlegen, Ändern und Löschen bewegt keine Datei.
- **Bibliothek nach Kategorie**: Navigation und Bibliothek zeigen auf Wunsch nur eine Kategorie, die Titelseite nennt sie samt vorgegebenem Profil.
- **Benennung je Kategorie**: Eine Kategorie kann eigene Vorlagen für Ordner- und Dateinamen haben, mit Vorschau. Sie gelten im Eingang und beim Umbenennen.
- **Titelsprache je Kategorie**: Titel und Folgentitel kommen auf Wunsch in einer anderen Sprache als der global eingestellten. Die Bibliothek lädt sie beim nächsten Einlesen neu, Dateien behalten ihre Namen, bis du sie umbenennst. Ohne eigene Sprache fragt MediaTaqqer TMDb nicht öfter als bisher.
- **Verteilen auf mehrere Platten**: Hat eine Kategorie mehrere Zielordner, verteilt MediaTaqqer neue Titel nach freiem Speicher, nach freiem Anteil, der Reihe nach oder fragt nach. Gerechnet wird mit dem ganzen Stapel, der Eingang nennt je Datei den Grund. Vorhandene Serien bleiben zusammen, bei verteilten entscheidet die Staffel.
- **Reserve je Laufwerk**: Neue Titel lassen ab Werk 20 GB frei, wahlweise auch einen Anteil. Neue Folgen vorhandener Serien dürfen die Reserve nutzen, mit Hinweis.
- **Eingang sortiert selbst**: Kategorien können Regeln haben, nach Originalsprache und Genre von TMDb. Passt genau eine, kommt ein neuer Titel ohne Rückfrage dorthin, die Liste nennt den Grund. Passen mehrere oder fehlt TMDb eine Angabe, steht die Datei auf „Prüfen“. Vorhandene Titel bleiben, wo sie sind.
- **Feste Kategorie je Eingangsordner**: Sie geht den Regeln vor. Passt sie nicht, etwa bei einem Film im Serien-Eingang oder einem Titel, der schon woanders liegt, fragt MediaTaqqer nach.
- **Vorlagen für neue Kategorien**: „Anime“, „Anime Filme“ und „Dokus“ füllen Symbol, Regel und Spurenprofil aus.
- **Kategorie im Eingang**: Jede Datei zeigt, in welche Kategorie sie kommt. Passen für einen neuen Titel mehrere, fragt MediaTaqqer einmal nach, weitere Folgen finden ihren Ordner selbst. Die Wahl gilt für alle Dateien des Titels.
- **Zielordner in der Systemprüfung**: Sie meldet je Kategorie Ordner, die fehlen, schreibgeschützt sind oder außerhalb der Freigaben liegen, sowie Reserve-Engpässe und mehrfach genutzte Laufwerke.
- **Speicherleiste & Übersteuern im Eingang**: Die Speicherleiste rechnet live mit den gesetzten Haken (gruppiert nach physischem Laufwerk) und sperrt das Einsortieren bei Überbuchung. Neue Titel lassen sich für den ganzen Stapel auf einen anderen Zielordner setzen („Neue Titel nach …“). Im Zuordnungsdialog steht der freie Platz je Zielordner, und für bestehende Serien ist ein bewusster Wechsel auf eine andere Platte möglich (mit Hinweis).
- **Kompletter Serien-Umzug bei voller Platte**: Reicht der Platz auf der Platte einer vorhandenen Serie nicht, bietet der Eingang an, den gesamten Serienordner gesichert über den Verlauf auf eine andere Platte derselben Kategorie umzuziehen.
- **Speicheranzeige im Kategorie-Dialog**: Der freie Platz je Ordner wird asynchron geladen, ohne den Dialog bei hängenden Netzlaufwerken zu blockieren. Geteilte physische Laufwerke werden direkt gekennzeichnet.

### Geändert
- **Ziel für neue Titel**: Wer mehrere Zielordner je Art hat, bekam Neues bisher immer in den ersten. Jetzt kommt es dorthin, wo am meisten frei ist. Mit „Der Reihe nach“ bleibt es fast wie bisher, abgesehen von der Reserve. Mit nur einem Ordner ändert sich nichts.
- **Volle Platte beim Einsortieren**: Statt den ganzen Stapel abzubrechen, scheitert nur die Datei, die nicht passt. Geprüft wird vor jeder Datei. Ist ein neuer Titel inzwischen auf einer anderen Platte angelegt worden, entsteht kein zweiter Ordner.
- **Fehlende Laufwerke im Eingang**: Ist ein Zielordner nicht erreichbar oder plötzlich leer, legt MediaTaqqer dort nichts mehr an, auch wenn das Laufwerk erst nach dem Einlesen verschwindet. Gesperrt sind nur noch Titel, die dort liegen könnten. Alles andere geht weiter.
- **Leerer weiterer Zielordner**: Liegt in einem von mehreren Zielordnern noch gar nichts, fragt der Eingang bei neuen Titeln nach, ob das Laufwerk eingehängt ist. Mit dem ersten Titel dort erledigt sich das.
- **Papierkorb je Laufwerk**: Umfasst eine Freigabe mehrere Platten, bekommt jede ihren eigenen Papierkorb. Wegwerfen und Ersetzen kopieren nichts mehr auf eine andere Platte. Vorhandene Papierkörbe gelten weiter.
- **Zurücknehmen über mehrere Platten**: Prüft vorher den Platz, zeigt den Fortschritt nach Bytes und lässt sich mitten in einer Datei abbrechen.
- **Zielordner gehören zu Kategorien**: Vorhandene Ordner und Profile übernimmt MediaTaqqer von selbst als „Serien“ und „Filme“. Die alten Angaben bleiben in der Datei stehen, damit die Rückkehr zu v2.5.0 möglich ist.
- **Zielordner dürfen sich nicht überschneiden**: Doppelte und ineinander liegende Zielordner lassen sich nicht mehr neu eintragen. Schon gespeicherte bleiben mit einem Warnhinweis möglich.
- **Einstellungen**: Zielordner und Profile stehen jetzt bei den Kategorien. Die Pfade für Jellyfin sind danach gruppiert. Haben sich Ordner geändert, bietet MediaTaqqer nach dem Speichern das Einlesen an.
- **Offene Eingangsliste**: Ändern sich die Kategorien, plant der Eingang vor dem Einsortieren neu. Dateien, deren Ziel sich dadurch ändert, verlieren ihren Haken und bleiben liegen. Dasselbe gilt, wenn neu dazugekommene Dateien die Verteilung verschieben.

### Behoben
- Eine geänderte Titelsprache gilt ab dem nächsten Einlesen, nicht erst nach bis zu sieben Tagen.
- Lagen Zielordner ineinander, etwa „serien“ und „serien/anime“, verschwanden die Titel des inneren beim Einlesen aus der Bibliothek.
- Wird ein Serienordner zum Filmordner oder umgekehrt, erkennt das nächste Einlesen seine Titel sofort neu. Eine Zuordnung von Hand gilt nur noch für ihre Art.
- Wer während des Einlesens die Zielordner änderte, konnte Titel aus dem Verzeichnis verlieren.
- Eine Folge, die auf einer anderen Platte schon vorhanden ist, wird im Eingang jetzt erkannt.
- Beim Zurücknehmen über Laufwerksgrenzen lag nach einem Absturz eine halbe Datei unter dem richtigen Namen.
- Nach einem Absturz beim Verschieben ließ sich der Vorgang nicht zurücknehmen, wenn beide Dateien vollständig dalagen. Halbe Kopien räumt MediaTaqqer jetzt selbst weg.
- Nach einem Absturz beim Ersetzen konnte ein neuer Versuch die schon übertragene Datei überschreiben.
- Kopien auf ein anderes Laufwerk behalten ihre Unix-Rechte, und auch verknüpfte Dateien lassen sich dorthin einsortieren.
- Zwei Ordner derselben Platte oder desselben NAS zählen bei der Speicherprüfung nur noch einmal. Ein Netzlaufwerk, das nicht antwortet, hält sie nicht mehr auf.

### Entfernt
- Der Hinweis „Jellyfin Prep“ in der Kopfzeile.

## [2.5.0] - 2026-12-24

### Hinzugefügt
- **Überwachter Eingang**: Je Eingangsordner einschaltbar. MediaTaqqer liest Neues selbst ein, sobald es vollständig angekommen ist, und meldet über den Webhook, was auf eine Entscheidung wartet.
- **Automatisch einsortieren**: Ebenfalls je Eingangsordner einschaltbar und ab Werk aus. Verschoben wird nur, was zweifelsfrei erkannt wurde.
- **Schnittstelle**: Download-Programme können fertige Ordner mit einem eigenen Schlüssel über `POST /api/inbox` anmelden.
- **Sicherungen**: MediaTaqqer sichert Einstellungen, Profile, Bibliothek und Verlauf täglich und vor jedem Versionswechsel. Wiederherstellen geht auf der neuen Seite „Version & Sicherung“.
- **Neue Versionen**: MediaTaqqer meldet sie mit ihrem Changelog, auf Wunsch auch über den Webhook. Die tägliche Nachfrage bei GitHub lässt sich abschalten.
- **Aktualisieren und zurückkehren**: Ohne Docker wechselt MediaTaqqer die Version selbst und prüft vorher die Prüfsumme. Wie man das einrichtet, steht in `docs/HOSTING.md`.
- **Übersicht auf der Startseite**: Zeigt, was im Eingang wartet und was in der Bibliothek offen ist, und führt direkt dorthin.

## [2.4.0] - 2026-12-24

### Hinzugefügt
- **Jellyfin-Anbindung**: Nach Einsortieren, Umbenennen, Spurenänderungen und Zurücknehmen nennt MediaTaqqer Jellyfin genau die geänderten Pfade. Ein voller Bibliotheksscan ist dafür nicht mehr nötig. Ist Jellyfin gerade aus, holt MediaTaqqer die Meldung nach. Die Pfadzuordnung zwischen beiden Programmen schlägt „Verbindung prüfen“ vor.
- **Jellyfin-Abgleich**: Neue Seite, die zeigt, was Jellyfin falsch oder gar nicht erkannt hat, welche Dateien dort fehlen und welche es nicht mehr gibt.
- **Webhook**: Meldet beendete Aufträge als JSON an eine eigene Adresse, zum Beispiel an Home Assistant.

## [2.3.0] - 2026-12-24

### Hinzugefügt
- **Profile für Spuren**: Je ein Profil für Filme und Serien, einzelne Titel können abweichen. Mitgeliefert sind „Deutsch“, „Anime“ (Originalton mit deutschen Untertiteln) und das bisherige „Jellyfin Standard (Deutsch)“. Eigene Presets gelten weiter und lassen sich auf der Seite Compliance-Check bearbeiten.
- **Verstöße in der Bibliothek**: MediaTaqqer zeigt bei jeder Datei, was vom Profil abweicht, und korrigiert Standard- und Forced-Angaben für ganze Titel oder eine Auswahl.
- **Sprache eintragen**: Spuren ohne Sprachangabe lassen sich für alle gleich aufgebauten Dateien einer Serie auf einmal benennen.
- **Spuren bereinigen**: Entfernt auf Wunsch andere Sprachen, sortiert die Spuren und bettet Untertiteldateien ein, ohne Bild und Ton umzurechnen. Deutsch, die Originalsprache und Spuren ohne Sprachangabe bleiben immer. Die neue Datei wird erst geprüft, dann kommt das Original in den Papierkorb; der Vorgang lässt sich zurücknehmen.
- **Empfehlung bei Dubletten**: MediaTaqqer vergleicht Quelle, Auflösung und Größe und nennt die bessere Datei. Gelöscht wird nichts von selbst.

### Geändert
- **Eingang**: Bei schon vorhandenen Folgen und Filmen steht dabei, ob die neue Datei besser oder schlechter ist.
- **Compliance-Check**: Meldungen nennen Sprachen mit deutschem Namen statt mit Kürzel.

## [2.2.0] - 2026-12-24

### Hinzugefügt
- **Bibliothek**: Neue Seite mit allen Filmen und Serien als Poster oder Liste, mit Suche, Filtern und Mehrfachauswahl. Eingelesen wird im Hintergrund, beim nächsten Mal öffnet MediaTaqqer nur geänderte Dateien. Vorhandene Ordner werden über ID, NFO-Datei oder Name erkannt; was unklar ist, lässt sich bestätigen oder von Hand zuordnen.
- **Titelseite**: Alle Staffeln und Folgen mit Auflösung, Laufzeit, Tonspuren und Untertiteln je Datei.
- **Fehlende Folgen**: Zeigt genau die Folgen, die schon ausgestrahlt sind und fehlen. Kommende Folgen stehen mit Datum dabei, Specials zählen nicht als fehlend.
- **Dubletten**: Findet dieselbe Folge in mehreren Dateien und denselben Film in mehreren Ordnern, auch unter anderem Namen.
- **Bestand umbenennen**: Bringt ausgewählte Titel mit Vorschau in die Form der Namensvorlagen, samt Untertiteln, Staffel- und Titelordner. Alles steht im Verlauf und lässt sich zurücknehmen.

### Geändert
- **Eingang**: Findet auch Serien- und Filmordner, die in der Bibliothek von Hand zugeordnet wurden, und trägt Einsortiertes gleich dort ein.
- **Zurücknehmen**: Wurde ein Ordner nach einem älteren Vorgang umbenannt, verlangt MediaTaqqer, zuerst das Umbenennen zurückzunehmen.

## [2.1.0] - 2026-12-24

### Hinzugefügt
- **Eingang**: Neue Seite für alles, was frisch angekommen ist. MediaTaqqer erkennt Serien und Filme gemischt, schlägt Titel, Folge und Ziel vor und nennt bei jedem Zweifel den Grund. Vorausgewählt ist nur, was sicher passt. Korrekturen von Hand merkt sich MediaTaqqer für die nächsten Folgen.
- **Einsortieren in die Bibliothek**: Verschieben, Kopieren oder Hardlink, je Eingangsordner einstellbar. Vorhandene Serien- und Filmordner werden über ID, NFO-Datei oder Titel und Jahr wiedergefunden, auch „Staffel 1“ oder Serien ohne Staffelordner. Untertitel ziehen mit um, Beispielvideos und Reste kommen auf Wunsch in den Papierkorb.
- **Schon vorhanden?** MediaTaqqer vergleicht Auflösung und Größe und fragt: überspringen, ersetzen oder bei Filmen als weitere Fassung ablegen.
- **DVD-Reihenfolge und durchlaufende Nummern**: Zählen Dateien anders als TMDb, lässt sich die passende Zählweise je Serie wählen. In der Bibliothek stehen immer die Nummern von TMDb, nach denen auch Jellyfin zählt. Specials kommen nach `Season 00`.
- **Namensvorlagen**: Ordner und Dateien der Bibliothek lassen sich einstellen, Vorgabe ist das Schema von Jellyfin mit `[tmdbid-…]`.
- **Zwischenspeicher für Online-Daten**: Antworten von TMDb und wunschliste.de gelten einen Tag. Das spart Anfragen und Wartezeit, in den Einstellungen lässt er sich leeren.

### Geändert
- **Dateinamen lesen**: Neu geschrieben und an über 200 Namensmustern geprüft. „Staffel 1 Folge 3“, „1. Staffel“, `S01E05a`, Datumsangaben und durchlaufend gezählte Folgen werden erkannt, Titel wie „Blade Runner 2049“, „1923“ oder „S.W.A.T.“ bleiben ganz.
- **Titelsprache**: Hat eine Folge in der eingestellten Sprache noch keinen Titel („Folge 5“), gilt der Originaltitel.
- **Anfragelimit von TMDb**: MediaTaqqer wartet kurz und versucht es erneut, statt sofort einen Fehler zu melden.

## [2.0.0] - 2026-12-24

### Wichtig beim Umstieg
- **Freigaben**: MediaTaqqer greift nur noch auf Ordner zu, die in den Einstellungen freigegeben sind. Ohne Freigabe lassen sich keine Dateien öffnen. Zuletzt benutzte Ordner werden zum Übernehmen vorgeschlagen, im Docker-Image ist `/media` bereits freigegeben.

### Hinzugefügt
- **Aufträge im Hintergrund**: Umbenennen, Packen, Compliance-Check, Auto-Fix, Zeitstempel und Titel-Tags laufen weiter, wenn der Browser geschlossen oder die Seite gewechselt wird. Eine Leiste am unteren Rand zeigt den Fortschritt und bricht ab. Lange Prüfungen blockieren kurze Aktionen wie das Umbenennen nicht.
- **Papierkorb**: Jede Freigabe hat einen eigenen Papierkorb. Er wird nach 30 Tagen geleert (einstellbar) und von Scans und Jellyfin übergangen.
- **Speicherprüfung**: Reicht der Platz auf dem Ziellaufwerk nicht, beginnt das Packen gar nicht erst.
- **Verlauf**: Umbenennen, Packen, GoPro, Spuränderungen und Auto-Fix stehen dauerhaft im Verlauf und lassen sich auch nach einem Neustart oder Absturz zurücknehmen. Vor dem Zurücknehmen fragt MediaTaqqer nach, vorhandene Dateien werden dabei nie überschrieben.
- **Anmeldung**: Auf Wunsch schützt ein Passwort alle Seiten. Nach mehreren falschen Eingaben gibt es eine Wartezeit, ein neues Passwort beendet alle offenen Sitzungen.
- **Systemprüfung**: Das Dashboard zeigt, ob MKVToolNix, ExifTool, Freigaben, Papierkorb, Speicherplatz und TMDb in Ordnung sind.
- **`/health`**: Adresse für Überwachung und Docker, das Image meldet seinen Zustand selbst.
- **Schreibgeschützte Freigaben**: Solche Ordner lassen sich ansehen und prüfen, aber nicht verändern.

### Geändert
- **Staffelordner packen**: Überflüssige Dateien kommen in den Papierkorb statt in einen Ordner `trash/` neben den Folgen. Untertitel und NFO-Dateien bleiben wie bisher unangetastet.
- **Ordnerauswahl**: Der Dialog beginnt bei den Freigaben statt bei den Laufwerken des Servers, Pfade erscheinen als „Freigabe:/Ordner“. Verknüpfungen, die aus einer Freigabe herausführen, werden abgelehnt.
- **.NET 11**: App, Docker-Image und CI nutzen .NET 11. Paketversionen stehen zentral in `Directory.Packages.props`, Warnungen gelten als Fehler.

### Behoben
- **MKVToolNix und ExifTool** wurden unter Linux und in Docker als „Nicht gefunden“ angezeigt, obwohl sie vorhanden waren.
- **Seitenüberschriften** waren teilweise hinter der Kopfleiste verdeckt.
- **Episodenliste exportieren** ließ die Seite abstürzen, wenn MediaTaqqer im Heimnetz über `http://` geöffnet war.

## [1.4.0] - 2026-12-24

### Hinzugefügt
- **Folgen von Hand zuordnen**: Datei und Folge auswählen, „Zuordnen“. Die Listen zeigen, welche Datei zu welcher Folge gehört, welche offen ist und welche Folge keine Datei hat.
- **Compliance-Check abbrechen**: Scan und Auto-Fix lassen sich abbrechen. Die gerade bearbeitete Datei wird dabei immer fertig geschrieben.
- **TMDb-Key prüfen**: Die Einstellungen testen den eingetragenen API-Key auf Knopfdruck.
- **Lizenz**: MediaTaqqer steht jetzt unter der MIT-Lizenz.

### Geändert
- **Zuordnung nach Nummer**: Dateien werden über die Staffel- und Folgennummer im Dateinamen zugeordnet statt über ihre Position in der Liste. „Der Reihe nach“ gibt es weiter, aber nur noch auf Knopfdruck.

### Behoben
- **Falsche Folgennamen bei Lücken**: Fehlte eine Datei, bekamen alle folgenden Dateien den Namen der falschen Folge. Dateien ohne erkannte Folge oder aus einer anderen Staffel werden jetzt nicht mehr umbenannt.
- **Umbenennen im Kreis**: Tauschen und Verschieben um eins (01→02, 02→03) funktioniert, bei einem Fehler wird der Ausgangszustand wiederhergestellt.
- **Häkchen „Sidecars“** hatte keine Wirkung.
- **Umlaute unter Linux und in Docker**: Ohne gesetzte Sprachumgebung schnitt MKVToolNix Spur- und Dateinamen am ersten Umlaut ab (aus „Größe“ wurde „Gr“). Externe Programme laufen jetzt immer mit UTF-8.
- **Datum setzen abbrechen**: Ein Abbruch beendet `mkvpropedit` und ExifTool nicht mehr mitten im Schreiben.
- **MKV-Editor und Auto-Fix änderten keine Dateien**: Spuren wurden mit einem falschen Selektor angesprochen, `mkvpropedit` lehnte deshalb jede Änderung ab. Beide Funktionen arbeiten jetzt mit echten Dateien.
- **Compliance-Check, Standardspuren**: Sind mehrere Audio- oder Untertitelspuren zugleich Standard, wird das jetzt erkannt und auf eine Spur korrigiert. Kommentarspuren werden dabei nicht mehr zum Standard.
- **Compliance-Check, externe Untertitel**: Untertiteldateien neben dem Video (z. B. `Film.de.forced.srt`) zählen mit und lösen keine falsche Meldung mehr aus.
- **Compliance-Check, Sprachen**: Alle Schreibweisen nach ISO 639 (`fr`/`fra`/`fre`, `de-AT` …) werden als dieselbe Sprache erkannt, nicht mehr nur Deutsch und Englisch.
- **TMDb-Fehler sind sichtbar**: Ein abgelehnter API-Key, ein erreichtes Anfragelimit oder eine fehlende Verbindung sahen bisher aus wie „keine Treffer“. Der Dialog nennt jetzt den Grund.
- **Ordner einlesen**: Ein gesperrter Unterordner oder eine defekte Verknüpfung beendete den Scan stillschweigend. Jetzt wird der Rest gelesen und das Übersprungene angezeigt, auch im Compliance-Check und im Ordnerdialog.
- **Einstellungspfad unter Linux**: Fehlt `~/.config` (frische Benutzer, Container, CI-Runner), wurde der Pfad relativ zum Arbeitsverzeichnis gebildet und die App brach mit `IOException` ab. Einstellungen und Presets nutzen jetzt immer einen absoluten Pfad (`AppDataPaths`).
- **Docker-Image**: Einstellungen und Presets liegen nun tatsächlich im Volume `/data` (`/data/MediaTaqqer`); das zuvor fehlende `_framework/blazor.web.js` ist wieder enthalten.
- **Tests**: Unit-Tests greifen nicht mehr auf das echte Benutzerprofil zu; NuGet-Warnung NU1903 (`Microsoft.Extensions.Validation`) behoben.

## [1.3.0] - 2026-11-12

### Geändert
- **Upgrade auf .NET 10**:
  - `TargetFramework` für `MediaTaqqer` und `MediaTaqqer.Tests` von `net9.0` auf `net10.0` angehoben.
  - Plattformübergreifende Pfadbehandlung (Backslash/Slash Normalisierung) in `RenameService` und `FolderPackerService` gehärtet.
  - Unit-Test-Pfadprüfungen für Linux- und Windows-Umgebungen harmonisiert.
  - Dokumentation (`README.md`, `PLAN.md`, `AGENTS.md`) auf .NET 10 aktualisiert.

## [1.2.0] - 2026-10-27

### Hinzugefügt
- **Shift+Klick Bereichsauswahl im Ordner-Dialog**:
  - Bereichsauswahl per Umschalt-Taste (Shift): Klick auf Ordner 1 und Shift-Klick auf Ordner 5 wählt alle Ordner von 1 bis 5 automatisch aus.
  - Funktioniert sowohl vorwärts (oben nach unten) als auch rückwärts (unten nach oben).
  - Unterstützt auch das Abwählen von Bereichen per Shift+Klick.
  - Doppelklick auf einen Ordner öffnet diesen direkt; einfacher Klick wählt ihn an/ab.
  - Textselektion beim Shift-Klick im Browser per `user-select: none` unterbunden.
  - `RangeSelectionHelper` mit 7 neuen Unit-Tests abgesichert.

## [1.1.0] - 2026-10-27

### Hinzugefügt
- **FolderPickerDialog Mehrfachauswahl**:
  - `AllowMultiSelect`-Parameter für Dialoge zur gleichzeitigen Auswahl beliebig vieler Verzeichnisse.
  - Checkboxen, Schnellauswahl-Aktionen ("Alle", "Keine", "Invertieren") und Auswahl-Zähler.
  - Behält ausgewählte Ordner über Ordner-Navigationen hinweg bei und zeigt sie als abwählbare Chips an.
- **Staffelordner packen (`FolderPacker`)**:
  - **Mehrfachauswahl für Quellordner**: Mehrere Episoden- bzw. Release-Ordner können nun auf einmal per Dialog gewählt werden.
  - **Serienordner-Scan mit 1-Klick**: Auswahl eines übergeordneten Serien-/Staffelordners liest automatisch alle Unterordner ein, setzt den Zielordner und erstellt sofort die Verschiebe-Vorschau.
  - **Pfade per Text einfügen**: Mehrere Ordnerpfade können direkt aus der Zwischenablage zeilenweise eingefügt werden.
  - Erweiterte Videoformat-Unterstützung (`.mkv`, `.mp4`, `.avi`, `.mov`, `.m4v`, `.wmv`, `.ts`, `.m2ts`, `.webm`, `.flv`).
  - Bereinigung von irreführenden Begriffen: Alle Bezüge zu "Discs" wurden entfernt; der Modus ist nun explizit als Serien- und Staffelordner-Packer deklariert.
- **Unit-Tests**:
  - Neue Tests für `PlanConsolidation` (Flaches Zusammenführen in Zielordner, Auslagerung von Non-Videos nach `trash/` und leere Zielverzeichnisse).

## [1.0.0] - 2026-10-19

### Hinzugefügt
- **Dashboard & App-Grundgerüst**: Blazor Server App (.NET 9) mit MudBlazor Theme (Dark Mode als Standard), Sidebar-Navigation und Schnellzugriff-Kacheln.
- **Serien & Filme umbenennen (`SeriesRename`)**:
  - Direktes Jellyfin-Namensformat (`Series S01E01 Title.ext` und `Movie (Year).ext`).
  - Begleitdateien-Synchronisation (Sidecars wie `.srt`, `.ger.forced.srt`, `.nfo`).
  - Smart Scene-Parser zur Bereinigung typischer Release-Tags (`1080p`, `x264`, `BluRay`...).
  - Automatische Staffelordner-Generierung (`Season 01/`).
  - Zwei-Panel-Layout mit flexibler Umsortierung, Fusion (Doppelfolgen) und Abschneide-Funktion.
- **Episodenguides (`EpisodeList`)**:
  - Scraping von wunschliste.de via `HtmlAgilityPack`.
  - Manueller Textimport & Export.
- **MKV-Track-Editor (`MkvEditor`)**:
  - Parsing von MKV-Tracks via `mkvmerge -J`.
  - Schnelle Header-Manipulation via `mkvpropedit` (Sprachen, Track-Namen, Default- und Forced-Flags, SDH & Kommentar-Flags).
  - Befehlsvorschau vor der Ausführung.
- **MKV Compliance-Check (`MkvCompliance`)**:
  - Massenprüfung beliebig vieler MKV-Dateien auf korrekte Sprache und Flags (Standard-Audio German, German Forced Subtitles).
  - 1-Klick Auto-Fix für alle behebbaren Track-Konfigurationsfehler.
  - Vordefinierte und anpassbare Regel-Presets.
- **Metadaten-Editor (`MetadataEditor`)**:
  - Sequenzielle Datumsanpassung (+1 Minute pro Datei) für MP4 und MKV.
  - Setzen des Titeltags über TagLibSharp und mkvpropedit.
- **Ordner packen & Konsolidieren (`FolderPacker`)**:
  - Disc-Konsolidierung (flaches Zusammenführen von Discs in Staffelordner mit Bereinigung von leeren Quellordnern).
  - Jellyfin Movie Packer: Automatische Erstellung isolierter Film-Ordner (`Movie (Year)/Movie (Year).ext`) inklusive passender Sidecars.
- **Schnellwerkzeuge (`QuickTools`)**:
  - GoPro-Sequenzierung (`GH010001` → chronologische Benennung).
  - MKVToolNix GUI Launcher.
- **TMDb-Integration (`TMDbService`)**:
  - Direkte Suche nach Serien und Filmen über die TMDb-API via `TMDbLib`.
  - Abruf aller Staffeln und Episodennamen mit einem Klick.
  - Reusable `TmdbSearchDialog` für schnelle Zuordnung.
- **Undo/Redo-System (`UndoService`)**:
  - Vollständige Historie aller Umbenennungen und Verschiebungen.
  - Rückgängigmachen (Undo) und Wiederholen (Redo) direkt in der UI und der AppBar.
- **Smart-Matching & Keyboard Shortcuts**:
  - Automatische Zuordnung von Videodateien zu Episodenlisten anhand erkannter Nummern (`AutoMatchFilesToEpisodes`).
  - Smart-Sortierung (`SmartSortFiles`).
  - Tastatur-Shortcuts: `Strg+Z` (Undo), `Strg+Enter` (Umbenennen ausführen).
- **Test-Suite**:
  - 26 Unit-Tests für Scraping, Rename-Logik, Compliance-Regeln, FolderPacker, GoPro-Sequenzierung, TMDb-Mapping und Undo-System.

