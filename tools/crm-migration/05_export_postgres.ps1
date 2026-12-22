<#
  BaudorfCRM (SQL Server) → eine NDJSON-Datei für den Import in PostgreSQL (06_postgres_load.sql).
  Jede Zeile: {"t":"schema.Tabelle","r":{...Datensatz...}}

  Aufruf:  .\05_export_postgres.ps1 -Ziel C:\Temp\crm-export
  Die Datei enthält personenbezogene Daten: nur verschlüsselt übertragen (scp) und danach löschen.
#>
param(
    [Parameter(Mandatory)] [string] $Ziel,
    [string] $Server = 'localhost\SQL2025',
    [string] $Datenbank = 'BaudorfCRM'
)
$ErrorActionPreference = 'Stop'

# Reihenfolge = Fremdschlüssel-Reihenfolge (muss zu 06_postgres_load.sql passen)
$tabellen = @(
    'ref.Kontaktrolle', 'ref.Merkmal', 'ref.Quelle', 'ref.Objektart', 'ref.Nutzungsart', 'ref.Objektstatus',
    'ref.Dealphase', 'ref.Absagegrund', 'ref.Aktivitaetskategorie', 'ref.Postleitzahl',
    'crm.Kontakt', 'crm.Kommunikation', 'crm.Adresse', 'crm.KontaktRolle', 'crm.KontaktMerkmal', 'crm.KontaktBeziehung',
    'crm.Suchprofil', 'crm.SuchprofilMerkmal', 'crm.SuchprofilObjektart',
    'crm.Objekt', 'crm.Energieausweis', 'crm.ObjektKontakt', 'crm.ObjektMerkmal', 'crm.ObjektZielgruppe',
    'crm.Deal', 'crm.Aktivitaet', 'crm.Datei', 'crm.Verlauf',
    'mig.Quelldatensatz', 'mig.IdZuordnung'
)

New-Item -ItemType Directory -Force $Ziel | Out-Null
$ausgabe = Join-Path $Ziel 'crm-daten.ndjson'
$teil = Join-Path $Ziel 'teil.ndjson'
if (Test-Path $ausgabe) { Remove-Item $ausgabe }
$anzahlen = [ordered]@{}

foreach ($t in $tabellen) {
    # mig.Quelldatensatz.Daten ist bereits JSON → als Objekt einbetten, nicht als Text
    $datensatz = if ($t -eq 'mig.Quelldatensatz') {
        "SELECT x.Id, x.Quelltabelle, x.QuellId, x.Behandlung, x.Begruendung, JSON_QUERY(x.Daten) AS Daten, x.MigriertAm FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES"
    } else {
        "SELECT x.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES"
    }
    $abfrage = "SET NOCOUNT ON; SELECT (SELECT '$t' AS t, JSON_QUERY(($datensatz)) AS r FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) FROM $Datenbank.$t x"
    & bcp $abfrage queryout $teil -c -C 65001 -T -S $Server | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "bcp fehlgeschlagen für $t" }
    $zeilen = 0
    if ((Get-Item $teil).Length -gt 0) {
        $bytes = [System.IO.File]::ReadAllBytes($teil)
        $strom = [System.IO.File]::Open($ausgabe, 'Append')
        $strom.Write($bytes, 0, $bytes.Length); $strom.Close()
        $zeilen = ([System.Text.Encoding]::UTF8.GetString($bytes) -split "`n" | Where-Object { $_.Trim() }).Count
    }
    $anzahlen[$t] = $zeilen
    Write-Host ("{0,-28} {1,7}" -f $t, $zeilen)
}
Remove-Item $teil -ErrorAction SilentlyContinue
$anzahlen | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $Ziel 'anzahlen.json')
Write-Host "Fertig: $ausgabe"
