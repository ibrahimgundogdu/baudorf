/* =====================================================================================
   baudorf-crm: Protokoll aller Änderungen (wer, wann, woher, was, vorher, nachher).
   Gilt für alle drei Bereiche des CRM: crm, web (baudorf.de) und care (Property Care).
   Mehrfach ausführbar. Auf dem Server, als postgres:
     runuser -u postgres -- psql -v ON_ERROR_STOP=1 -1 -d baudorf-crm -c 'SET ROLE baudorf_crm' -f 11_protokoll.sql
   (Entwicklung: als baudorf_dev in baudorf_crm_dev, ohne SET ROLE.)
   ===================================================================================== */

CREATE TABLE IF NOT EXISTS crm."Protokoll" (
    "Id"          bigint GENERATED ALWAYS AS IDENTITY CONSTRAINT "PK_Protokoll" PRIMARY KEY,
    "Zeitpunkt"   timestamp(0) NOT NULL,
    "Bereich"     varchar(10) NOT NULL CONSTRAINT "CK_Protokoll_Bereich" CHECK ("Bereich" IN ('crm', 'web', 'care')),
    "Entitaet"    varchar(60) NOT NULL,
    "EntitaetId"  varchar(80) NOT NULL,
    "Vorgang"     varchar(10) NOT NULL CONSTRAINT "CK_Protokoll_Vorgang" CHECK ("Vorgang" IN ('angelegt', 'geändert', 'gelöscht')),
    "Bezeichnung" varchar(300),
    "Benutzer"    varchar(200) NOT NULL,
    "BenutzerId"  varchar(80),
    "Quelle"      varchar(60) NOT NULL,
    "Geraet"      varchar(120),
    "Ip"          varchar(45),
    -- [{"f": Feld, "a": vorher, "n": nachher}, …]
    "Aenderungen" jsonb NOT NULL DEFAULT '[]'
);
CREATE INDEX IF NOT EXISTS "IX_Protokoll_Datensatz" ON crm."Protokoll" ("Bereich", "Entitaet", "EntitaetId", "Id" DESC);
CREATE INDEX IF NOT EXISTS "IX_Protokoll_Zeitpunkt" ON crm."Protokoll" ("Zeitpunkt" DESC);
