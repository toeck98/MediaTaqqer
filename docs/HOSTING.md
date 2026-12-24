# MediaTaqqer dauerhaft betreiben

## Docker (empfohlen)

```yaml
services:
  mediataqqer:
    image: ghcr.io/toeck98/mediataqqer:2.5.0
    container_name: mediataqqer
    restart: unless-stopped
    ports:
      - "8080:8080"
    environment:
      TZ: Europe/Berlin
    volumes:
      - ./data:/data
      - /pfad/zu/medien:/media
```

**Aktualisieren:** Versionsnummer ändern, dann `docker compose up -d`. Vor dem ersten Start der anderen Version sichert MediaTaqqer
seine Daten selbst.

**Zurück:** Alte Versionsnummer eintragen, dann `docker compose up -d`. Sollen auch Einstellungen und Verlauf zurück, merke vorher
unter *Version & Sicherung* die passende Sicherung vor.

## Ohne Docker

Damit MediaTaqqer sich selbst aktualisieren kann, liegt jede Version in einem eigenen Ordner. Die Verknüpfung `current` zeigt auf die,
die läuft:

```
/opt/mediataqqer/
├── releases/
│   ├── v2.5.0/
│   └── v2.6.0/
└── current → releases/v2.6.0
```

Beim Wechseln lädt MediaTaqqer das Archiv vom GitHub-Release, prüft die Prüfsumme, entpackt es, stellt `current` um und beendet sich
mit dem Code 75. Der Dienst startet es daraufhin neu. Drei Versionen bleiben liegen, darunter immer die laufende.

Nötig sind die ASP.NET Core Runtime 11, MKVToolNix und für MP4-Metadaten ExifTool.

### Linux mit systemd

```bash
sudo useradd --system --home-dir /var/lib/mediataqqer --create-home mediataqqer
sudo mkdir -p /opt/mediataqqer/releases/v2.5.0
sudo tar -xzf MediaTaqqer-v2.5.0-linux-x64.tar.gz -C /opt/mediataqqer/releases/v2.5.0
sudo ln -s releases/v2.5.0 /opt/mediataqqer/current
sudo chown -R mediataqqer: /opt/mediataqqer
```

`/etc/systemd/system/mediataqqer.service`:

```ini
[Unit]
Description=MediaTaqqer
After=network-online.target
Wants=network-online.target

[Service]
User=mediataqqer
WorkingDirectory=/opt/mediataqqer/current
ExecStart=/usr/bin/dotnet /opt/mediataqqer/current/MediaTaqqer.dll
Environment=ASPNETCORE_URLS=http://0.0.0.0:8080
Environment=XDG_CONFIG_HOME=/var/lib/mediataqqer
Restart=on-failure
RestartSec=2

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now mediataqqer
```

Der Benutzer `mediataqqer` braucht Schreibrechte in den Medienordnern.

### Windows

Lege den gleichen Aufbau an, zum Beispiel unter `C:\MediaTaqqer`, und die Verknüpfung in der Eingabeaufforderung mit
`mklink /J C:\MediaTaqqer\current C:\MediaTaqqer\releases\v2.5.0`. Starten lässt es sich mit dieser `start.cmd`, etwa über die
Aufgabenplanung bei der Anmeldung:

```bat
@echo off
set ASPNETCORE_URLS=http://0.0.0.0:8080
:start
cd /d C:\MediaTaqqer\current
dotnet C:\MediaTaqqer\current\MediaTaqqer.dll
set RESULT=%ERRORLEVEL%
cd /d C:\MediaTaqqer
if %RESULT%==75 goto start
```

### Wenn eine neue Version nicht startet

Stelle die Verknüpfung von Hand zurück:

```bash
sudo ln -sfn releases/v2.5.0 /opt/mediataqqer/current
sudo systemctl restart mediataqqer
```

## Sicherungen

MediaTaqqer sichert täglich und vor jedem Versionswechsel Einstellungen, Profile, Bibliothek und Verlauf nach `backups` im Datenordner
(Docker: `/data/MediaTaqqer/backups`). Es bleiben sieben tägliche, fünf vor Versionswechseln und drei vor Wiederherstellungen. Von Hand
angelegte löscht nur du.

Die Sicherungen liegen auf demselben Datenträger wie die Daten. Gegen einen Defekt hilft nur eine Kopie an einem anderen Ort. Darin
stehen auch die Schlüssel für TMDb, Jellyfin, den Webhook und die Schnittstelle, das Passwort dagegen nicht.
