# Carit Network Monitor – Version 0.6.2

Wiederhergestellter Entwicklungsstand aus der gemeinsamen Chat-Unterhaltung
vom 16.12.2026. Enthält sämtliche bisher besprochenen C#-Klassen,
die Konfiguration und den Datenbankaufbau bis zur HTTPS-Überwachung.
Es handelt sich um eine Rekonstruktion aus dem Chat, nicht um eine Kopie
des tatsächlichen Ordners vom Büro-PC. Die HTTPS-Erweiterung ist noch nicht
durch einen Funktionstest auf Windows bestätigt.

## 1. Voraussetzungen

- Windows mit .NET 10 SDK
- Visual Studio Code und C#-Erweiterung von Microsoft
- Optional: DB Browser for SQLite zur Datenbankkontrolle
- Internetzugang zu nuget.org für die erstmalige Paketwiederherstellung

Keine separate SQLite-Installation und kein Datenbankserver erforderlich.

## 2. Projekt öffnen

ZIP entpacken, am besten in C:\Entwicklung. Den darin enthaltenen Projektordner
CaritNetworkMonitor in VS Code öffnen. Im PowerShell-Terminal:

```powershell
cd C:\Entwicklung\CaritNetworkMonitor
dotnet --version
dotnet restore
dotnet build
```

Die exakten Paketversionen des Büro-PCs sind nicht überliefert. Die
Projektdatei verwendet Microsoft.Extensions.Hosting und Microsoft.Data.Sqlite
in der 10.0-Patchreihe (Floating-Version 10.0.*) und DnsClient 1.8.0.
Bei einer späteren produktiven Freigabe sollten die erfolgreich getesteten
Versionen festgeschrieben werden. Die lokale NuGet.Config verwendet
nuget.org wie bei der früheren Fehlerbehebung.

## 3. Konfiguration für zu Hause

Die originale appsettings.json in diesem Archiv enthält die zuletzt
besprochenen Büro-Testwerte (Gateway 192.168.66.254, DNS 192.168.66.10).

Für zu Hause:

```powershell
Copy-Item .\appsettings.json .\appsettings.Buero.json
Copy-Item .\appsettings.Zuhause.example.json .\appsettings.json -Force
ipconfig
Get-DnsClientServerAddress -AddressFamily IPv4
```

In appsettings.json unter Monitoring -> Targets den Gateway-Eintrag an das
Standardgateway des verwendeten Netzwerkadapters anpassen und Enabled auf true
setzen. In der Vorlage ist 192.168.1.1 nur ein Beispiel und der Gateway-Ping
vorsorglich deaktiviert. Der System-DNS bleibt aktiviert. Den Büro-DNS
192.168.66.10 nur wieder aktivieren, wenn er tatsächlich erreichbar und für
diese Messumgebung vorgesehen ist. Öffentliche DNS-Ziele sind wie im Büro
deaktiviert; öffentliche Ping-Ziele bleiben aktiv. Änderungen werden nach
dem Neustart übernommen.

## 4. Starten

```powershell
dotnet run
```

Die Anwendung mit STRG+C beenden. Nach ca. 90–120 Sekunden sollten die Ping-,
DNS- und HTTPS-Ausgaben sowie die Qualitätsberichte sichtbar sein.

## 5. SQLite-Datenbank öffnen

Die Datenbank wird beim ersten Programmstart automatisch erstellt:

```text
bin\Debug\net10.0\Data\CaritNetworkMonitor.db
```

Den exakten Pfad zeigt die Konsole an. Die Datenbank enthält fünf Tabellen:

| Tabelle | Inhalt |
|---|---|
| Measurements | Ping-Messwerte |
| Incidents | ICMP-Störungen mit Beginn, Ende und Dauer |
| QualityMetrics | Paketverlust, RTT-Statistik und RTT-Schwankungen |
| DnsMeasurements | DNS-Abfragen |
| HttpMeasurements | HTTPS-Abfragen |

Unter Scripts/SQL-Auswertungen.sql findest du Abfragen für DB Browser for SQLite.
Jeweils die gewünschte Abfrage markieren und ausführen.

Die historischen Messdaten vom Büro sind nicht im Archiv enthalten. Ohne
Originaldatenbank kann nur eine neue, leere Datenbank angelegt werden. Falls
du die Historie später übernehmen möchtest: die Anwendung und DB Browser im
Büro vollständig beenden und die konsistente Datenbankdatei (bei vorhandenem
WAL ggf. per SQLite-Backup sichern) übertragen. Vor dem Ersetzen der
Zieldatenbank eine Sicherung anlegen. Nicht laufend verwendete DB-Dateien
blind kopieren. Büro- und Heimmessungen sollten getrennt bleiben.

## 6. Aktueller Entwicklungsstand

- 0.1.0: Grundgerüst und Konfiguration
- 0.2.0: parallele Ping-Abfragen
- 0.3.0: SQLite-Messwertspeicherung
- 0.4.0: Störungsbeginn, Störungsende und Ausfalldauer
- 0.5.0: Qualitätsanalyse über die letzten 60 Sekunden
- 0.6.1: DNS-Überwachung, inklusive numerischem Vergleich von DNS-Code 0
- 0.6.2: HTTPS-Überwachung, jetzt als Quellcode enthalten; Funktionstest offen

Nächster Schritt: 0.6.2 kompilieren und praktisch testen, anschließend
0.6.3 (übergreifende Störungsklassifizierung).

## 7. Bekannte Einschränkungen

- Der ursprüngliche Quellcode auf dem Büro-PC wurde nicht direkt ausgelesen.
  Formatierung und Projektdaten wurden aus dem Verlauf rekonstruiert.
- In der Umgebung, in der dieses Archiv zusammengestellt wurde, ist das
  .NET SDK nicht installiert; kein C#-Build und kein Windows-Livetest möglich.
- DNS-Timeouts können teilweise noch als ERROR gespeichert werden.
- DNS und HTTPS erzeugen bisher keine eigenen Incidents.
- Qualitätsdaten enthalten überlappende Zeitfenster; Messwerte nicht addieren.
- SQLite-Schreibfehler können zu Datenlücken führen; keine Wiederholungspufferung.
- Die noch ausstehenden Sonderfalltests von 0.4.0 bleiben offen.
- Der Datenbankpfad liegt derzeit im Build-Ordner. Vor dem produktiven Einsatz
  soll er nach ProgramData verlagert werden.
- Windows-Dienst, Webdashboard, Aufbewahrung und CSV-Export sind noch nicht
  implementiert. Diese Version ist für Entwicklung und Tests gedacht.
