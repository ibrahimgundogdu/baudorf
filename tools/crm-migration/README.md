# CRM-Migration: BauDorf (Altsystem) → BaudorfCRM

Normalisierte Neuablage der Daten aus dem alten CRM. Die Quelldatenbank `BauDorf` wird nur gelesen.

| Skript | Zweck |
|---|---|
| `01_schema.sql` | Legt `BaudorfCRM` **neu an** (DROP + CREATE) mit den Schemas `ref` (Auswahllisten), `crm` (Daten) und `mig` (Protokoll). Trennt dabei alle offenen Verbindungen zur Datenbank (auch SSMS). |
| `02_migration.sql` | Übernimmt alle Daten in einer Transaktion. Jede Quellzeile wird als JSON in `mig.Quelldatensatz` gesichert. |
| `03_pruefung.sql` | Prüft auf Vollständigkeit. Nur wenn **keine** Prüfung einen Fehler meldet, entfernt es die Hilfstabellen (`mig.KundenQuelle`, `mig.ImportZeile`, `mig.ImportAuswahl`) und die Hilfsfunktionen. |

Ausführen (SQL Server 2025, Instanz `SQL2025`). `-I` ist Pflicht, weil sonst `QUOTED_IDENTIFIER` aus ist:

```powershell
sqlcmd -S "localhost\SQL2025" -E -C -b -I -f 65001 -i 01_schema.sql
sqlcmd -S "localhost\SQL2025" -E -C -b -I -f 65001 -i 02_migration.sql
sqlcmd -S "localhost\SQL2025" -E -C -b -I -f 65001 -W -s "|" -i 03_pruefung.sql
```

`02` kann nicht zweimal hintereinander laufen: Für einen Neulauf immer erst `01` ausführen.

## Übertragung nach PostgreSQL (Server, DB `baudorf-crm`)

| Skript | Zweck |
|---|---|
| `04_postgres_schema.sql` | Dasselbe Modell für PostgreSQL. Namen bleiben PascalCase in Anführungszeichen, wie bei EF Core/Npgsql. |
| `05_export_postgres.ps1` | Exportiert alle Tabellen aus `BaudorfCRM` in eine NDJSON-Datei (`{"t": Tabelle, "r": Datensatz}`). |
| `06_postgres_load.sql` | Lädt die Datei in einer Transaktion, prüft die Zeilenzahl je Tabelle und setzt die Identitätsfolgen. |
| `07_eingang.sql` | Tabelle `crm."Eingang"` für die Formulare der Websites. Mehrfach ausführbar, Aufruf steht im Skript. |
| `08_eingang_bestaetigung.sql` | Zwei Spalten: wann und von wem ein Widerruf bestätigt wurde. Mehrfach ausführbar. |
| `09_alte_anfragen.sql` | Läuft in der Datenbank der Website: übergibt Anfragen aus der Zeit vor der CRM-Anbindung an den Posteingang. |
| `10_kalender.sql` | Kalender im CRM: Benutzer (E-Mail für Erinnerungen), Erinnerungen, Serien. Vor dem Deploy ausführen. |

```powershell
.\05_export_postgres.ps1 -Ziel C:\Temp\crm-export
```
```bash
# Datenbank und Rolle anlegen: deploy/create-app-db.sh (auf dem Server: baudorf-create-db baudorf-crm baudorf_crm)
runuser -u postgres -- psql -v ON_ERROR_STOP=1 -d baudorf-crm -f 04_postgres_schema.sql
cd <export-verzeichnis> && runuser -u postgres -- psql -v ON_ERROR_STOP=1 -1 -d baudorf-crm -f 06_postgres_load.sql
```
Die Exportdatei enthält personenbezogene Daten. Sie wird nur per scp übertragen und danach auf beiden Seiten gelöscht.

## Datenmodell

- **Kontakt** ist Person *oder* Unternehmen (`Kontaktart`). Personen hängen über `FirmaId` an ihrem Unternehmen.
  Firmenbezogene Angaben (Webseite, Adresse, Rollen, Merkmale, Ankaufsprofil) liegen am Unternehmen.
- Kommunikation, Adressen, Rollen, Merkmale und Suchprofile sind eigene Tabellen (1:n bzw. n:m).
- Objekte mit Energieausweis (1:1), Merkmalen, Zielgruppen und beteiligten Kontakten (Eigentümer, Ansprechpartner …).
- Aufgaben, Termine und Notizen stehen zusammen in `crm.Aktivitaet` (`Typ`).
- Auswahllisten stehen in `ref` (eine Tabelle je Liste). Die Merkmale sind nach Assetklasse, Strategie und Ausstattung gruppiert.

## Was nicht übernommen wird

Das alte Objektmodell (`Objekte`, `ObjektFotos` usw.), Demo-/Testdaten, Sitzungstokens, Passwörter und die technischen Protokolle werden nicht übernommen.
Sie bleiben in `BauDorf` und sind in `mig.Quelldatensatz` mit Begründung protokolliert.
Kontakte aus `Kunden_Backup` und aus den Importtabellen werden nur übernommen, wenn sie in `Kunden` fehlen. Sie tragen einen Warnhinweis.

Die Skripte enthalten keine personenbezogenen Daten. Die Datenbanken selbst dürfen nicht ins Repository.
