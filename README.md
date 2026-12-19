# LemkeLab Live · 1.0

Eigenständiges Visual-Studio-Projekt für das bestehende Lemke HomeLab. ASP.NET Core/.NET 10, minimalistisches JSON-Backend, responsive HTML/CSS/JavaScript-Oberfläche, Linux-Datensammler und automatisierte Tests. Das bisherige statische Dashboard bleibt unverändert.

## Architektur

```text
Browser -- HTTPS/Access --> lemke-management -- localhost:8085 --> Web-UI / GET API
                                                             |
                                                       ASP.NET Core
                                                             |
Systemd-Collector -- Bearer-Token + localhost:8086 --> POST /internal/snapshot
  |                           keine Browserfreigabe
  +-- /proc, /sys, statvfs("/")
  +-- localhost:3001/api/status-page/homelab-live + heartbeat
```

Der Container liest weder Host-Dateien noch Docker-Socket. Nur der unprivilegierte Host-Collector liest öffentliche Linux-Messwerte und die lokale Kuma-Statusseiten-API. Das .NET-Backend speichert den letzten Snapshot ausschließlich im RAM. Nach einem Neustart wartet die Oberfläche auf den ersten neuen Snapshot. Die eigentliche Langzeit-Historie bleibt in Netdata und Uptime Kuma.

Die bisherige Optik bleibt erhalten, die vier statischen Hardware-Kacheln werden durch Live-Werte ersetzt: CPU, RAM, CPU-Temperatur, Root-Dateisystem. Zusätzlich: Uptime, Hostname, Monitor-Status, Ping, 24h-Verfügbarkeit, Messzeitpunkte, Suche, Filter, Projekte und bestehende Schnellzugriffe. Wartungseinträge bleiben statische Angaben.

Es gibt keine simulierten Online-Anzeigen: bei fehlender Quelle oder abgelaufenen Messwerten wird dies ausdrücklich angezeigt. Kuma nutzt eine interne API, die sich bei Updates ändern kann; die Statusdaten können bis zu fünf Minuten gecacht sein. Heartbeats älter als zehn Minuten werden als unbekannt ausgewiesen. Der Collector läuft ungefähr alle 30 Sekunden, die UI fragt alle 15 Sekunden ab; Snapshots älter als 90 Sekunden werden als veraltet markiert. Kein unmittelbarer Alarmersatz.

## Lösung öffnen und testen (Windows)

.NET 10 SDK und Visual Studio mit ASP.NET-Workload installieren. Dann:

```powershell
dotnet restore .\LemkeLab.Live.sln
dotnet build .\LemkeLab.Live.sln -c Release --no-restore
dotnet test .\LemkeLab.Live.sln -c Release --no-build
```

Tests: NUnit für Validierung, Zeitgrenzen, Replay-Schutz, Ingest-Authentifizierung, Porttrennung und ASP.NET-Core-Integration (WebApplicationFactory); Python-Unittests für Linux- und Kuma-Auswertung.

```powershell
python -m unittest discover -s collector/tests -v
node --check src/LemkeLab.Dashboard/wwwroot/app.js
node --test tests/frontend/live.test.cjs
```

Für lokale Entwicklung ohne Pi ein temporäres Token ausschließlich für den Entwicklungsmodus in der PowerShell setzen (kein Produktionsgeheimnis):
```powershell
$env:Dashboard__DevToken = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
dotnet run --project .\src\LemkeLab.Dashboard
```
Browser: http://localhost:8080. Kein Collector bedeutet ehrlich „Warte auf Messdaten“. Um mit lokalen Testdaten zu experimentieren, in einem zweiten PowerShell-Fenster den gleichen DevToken setzen, einen synthetischen Test-Snapshot mit aktueller UTC-Zeit und Bearer-Header an localhost:8081 schicken; das Beispiel `deploy/dev-snapshot.ps1` verwendet dazu ein interaktives Token-Feld. Kein Testgenerator im Produktiv-Image.

## Pi-Installation (neben dem bisherigen Dashboard)

### 1. In Kuma eine Statusseite erzeugen

In Uptime Kuma unter Statusseiten eine neue Statusseite mit Slug **homelab-live** erstellen, alle gewünschten Monitore (Public/Private, Internet, FRITZ!Box, Portainer) zu einer Gruppe hinzufügen und veröffentlichen. Das bedeutet nur, dass die lokale Kuma-API die Daten der Statusseite liefert. **Keine neue öffentliche Route für die Statusseite erstellen**; die bestehende monitor.lemke-lab.com-Access-App muss weiterhin die gesamte Domain einschließlich `/api/status-page/*` schützen. Nicht öffentliche Informationen nur hier aufnehmen, wenn der Access-Schutz verifiziert ist.

Auf dem Pi zur Kontrolle:
```bash
curl -fsS http://127.0.0.1:3001/api/status-page/homelab-live >/dev/null && echo "Kuma-Seite OK"
curl -fsS http://127.0.0.1:3001/api/status-page/heartbeat/homelab-live >/dev/null && echo "Kuma-Heartbeat OK"
```

### 2. ZIP übertragen und Container starten

ZIP in Windows entpacken; PowerShell im übergeordneten Ordner öffnen:

```powershell
scp -r .\LemkeLab.Live homelab:~/homelab/stacks/
ssh homelab
```

Pi:
```bash
cd ~/homelab/stacks/LemkeLab.Live
sudo bash deploy/setup-host.sh
sudo docker compose config --quiet
sudo docker compose up -d --build
sudo docker compose ps
curl -fsS http://127.0.0.1:8085/healthz
```

Die erste Docker-Kompilierung kann mehrere Minuten dauern und benötigt Internet für Microsoft-Images. Kein laufendes Projekt wird überschrieben. Das dedizierte Netzwerk heißt br-lemkelive; die Guard-Regeln betreffen ausschließlich dieses Interface. Der Host-Setup-Installer erzeugt den geheimen Token automatisch (nicht ausgeben, nicht committen) und installiert den Collector und die Guard-Regeln. Der Guard wird vor Docker beim Systemstart eingeplant. Die Dienste werden jetzt nicht extern freigegeben.

### 3. Datensammler starten

```bash
sudo systemctl start dashboard-collector.service
sudo systemctl enable --now dashboard-collector.timer
sudo journalctl -u dashboard-collector.service -n 10 --no-pager
curl -fsS http://127.0.0.1:8085/api/dashboard
```

Erwartet: JSON mit einem aktuellen capturedAt, stale=false, Hostname homelab und Monitordaten sofern die Statusseite existiert. Kein Token in der JSON-Antwort. Falls der Collector fehlschlägt, erst Journal prüfen; keine Firewall-Beschränkung pauschal deaktivieren. Der Ingest-Port 8086 ist nur localhost, separate Kestrel-Portprüfung + Bearer-Token.

### 4. Lokal prüfen

In Windows eine vorübergehende PowerShell-Sitzung:
```powershell
ssh -N -L 127.0.0.1:8085:127.0.0.1:8085 homelab
```
Öffne http://localhost:8085 und teste Live-Werte, Suche, Navigation sowie Mobilansicht.

### 5. Optional: Cloudflare-Veröffentlichung (erst nach lokalen Tests)

- In Zero Trust zuerst eine neue Self-hosted Access-Anwendung für **dashboard.lemke-lab.com** erstellen, ohne Pfadeinschränkung. Policy HomeLab Private Users, ausschließlich One-time PIN (MFA wäre zusätzliche Sicherheit), Session 8h. AUD-Tag ermitteln.
- Pi: `sudo bash deploy/allow-management-ui.sh` – erweitert die bereits vorhandene cf-mgmt-Firewall gezielt um 8085. Falls die Firewall von der erwarteten Konfiguration abweicht, bricht das Skript ab. Niemals Port 8086 erlauben.
- Pi: `sudo -u cf-mgmt curl -fsS http://127.0.0.1:8085/healthz` muss erfolgreich sein.
- Pi: `sudo -u cf-mgmt curl -sS --max-time 5 http://127.0.0.1:8086/` muss scheitern.
- Unter Networking → Tunnels → **lemke-management** → Routes eine Published application für dashboard.lemke-lab.com → http://127.0.0.1:8085 erstellen. **Protect with Access** aktivieren und korrekten AUD dieser neuen Anwendung eintragen. Erst danach speichern.
- Windows: `curl.exe -I https://dashboard.lemke-lab.com` muss ohne Anmeldung 302 zur Cloudflare-Access-Seite liefern, kein 200. Inkognito Browser + iPhone über Mobilfunk testen.
- Alte Startseite lemke-lab.com beibehalten, bis du mit der neuen zufrieden bist. Erst dann ggf. getrennt umziehen; keine automatische DNS-Änderung.

### Sicherheitskontrollen

```bash
sudo ss -ltnp | grep -E '8085|8086'
sudo nft list table inet lemkelab_live_guard
sudo -u lemkelab-collector test -w /var/run/docker.sock && echo WARNUNG || echo OK
sudo docker inspect lemkelab-live --format '{{.Config.User}} {{.HostConfig.ReadonlyRootfs}}'
curl -s -o /dev/null -w '%{http_code}\n' -X POST http://127.0.0.1:8085/internal/snapshot
curl -s -o /dev/null -w '%{http_code}\n' -X POST http://127.0.0.1:8086/internal/snapshot
```
Erwartet: localhost-Bindings, UID 1654/read-only true, letzter Test 401, vorletzter 404. Andere Container im bestehenden öffentlichen Netzwerk dürfen den separaten Dashboard-Container nicht direkt erreichen. Die nft-Regeln sperren neue weitergeleitete Verbindungen in/aus der Bridge und neue eingehende Verbindungen von ihr zum Host. Host und privilegierte lokale Benutzer behalten grundsätzlich Zugriff. Kein Ersatz für VLAN-Isolation oder einen Pentest. Bei fehlender Firewall-Regel oder Access-Schutz Route nicht veröffentlichen; nach Neustarts überprüfen. Keine Host-/Docker-Admin-Berechtigungen im Backend. Secret liegt nur auf dem Host und wird andernorts nicht gespeichert oder ausgegeben.

### Wartung/Entfernen

- Docker-Image/Framework regelmäßig durch `sudo docker compose build --pull && sudo docker compose up -d` aktualisieren (nach Tests).
- Collector: nach Quellcode-Update `sudo bash deploy/setup-host.sh`.
- Entfernen: erst Cloudflare-Route löschen, Timer stoppen (`sudo systemctl disable --now dashboard-collector.timer`), dann `sudo docker compose down`. Die neue Guard-Regel und das Port-8085-Allow bleiben zunächst bestehen; bei endgültiger Deinstallation Einträge gezielt entfernen. Den bisherigen Tunnel und andere Dienste nicht verändern. Produktions-Token bei Verdacht auf Kompromittierung rotieren.
- Backup des Sourcecodes und Secret-Verzeichnis separat, kein Token in Git. Bei der Sicherung von /etc die Zugangsdaten verschlüsseln.

## Quellen
- Kuma-Statusseiten: https://github.com/louislam/uptime-kuma/wiki/Status-Page
- Kuma-API: https://github.com/louislam/uptime-kuma/wiki/Internal-API
- ASP.NET Core-Integrationstests: https://learn.microsoft.com/aspnet/core/test/integration-tests
- Docker-Portfreigaben: https://docs.docker.com/engine/network/port-publishing/

## Teststatus bei Übergabe

Python-Unittests: 18/18 erfolgreich. Frontend-Logiktests: 6/6 erfolgreich (Node mit DOM-Mock, kein echter Browser). JavaScript-Syntax geprüft. .NET SDK und Docker sind in der Erstellungsumgebung nicht verfügbar; daher sind C#-Build, NUnit-Ausführung und Pi-Docker-End-to-End-Test noch ausstehend. Die CI-Datei ist vorbereitet, wurde nicht ausgeführt. Es handelt sich nicht um ein bereits installiertes oder produktiv getestetes System.
