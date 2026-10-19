# 📋 Anweisungen für KI-Agenten (MediaTaqqer)

Diese Datei enthält Richtlinien und Anweisungen für alle KI-Agenten, die an diesem Projekt arbeiten.

---

## 📌 Allgemeine Arbeitsprinzipien

1. **Fleißig committen**:
   - Nach jedem abgeschlossenen Feature, Teilschritt oder Refactoring wird ein sauberer Git-Commit mit prägnanter Commit-Message (z.B. nach Conventional Commits: `feat:`, `fix:`, `refactor:`) erstellt.
   - Vor jedem Commit sicherstellen, dass `dotnet build` fehlerfrei und ohne Warnungen durchläuft.

2. **Dokumentation & Plan synchron halten**:
   - Fortschritte immer in [`PLAN.md`](PLAN.md) aktualisieren und erledigte Punkte abhaken.

3. **Technologie-Fokus**:
   - Blazor Server (.NET 9) mit MudBlazor (Dark Mode Standard).
   - Saubere Trennung von UI (Razor Components) und Business Logic (Services mit Dependency Injection).
   - Zielsystem ist Windows; Dateipfade und externe CLI-Tools (MKVToolNix, ExifTool) müssen robust behandelt werden.

---

## ✍️ Benutzer-Anweisungen

*(Hier kannst du eigene Notizen, Coding-Regeln oder Vorgaben eintragen, die der Agent immer beachten soll)*

