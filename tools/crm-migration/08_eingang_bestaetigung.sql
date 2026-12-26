/* =====================================================================================
   baudorf-crm: Eingangsbestätigung für Widerrufe (wann und von wem gesendet).
   Mehrfach ausführbar. Vor der neuen CRM-Version ausführen, auf dem Server als postgres:
     runuser -u postgres -- psql -v ON_ERROR_STOP=1 -1 -d baudorf-crm -c 'SET ROLE baudorf_crm' -f 08_eingang_bestaetigung.sql
   ===================================================================================== */
ALTER TABLE crm."Eingang" ADD COLUMN IF NOT EXISTS "BestaetigtAm" timestamp(0);
ALTER TABLE crm."Eingang" ADD COLUMN IF NOT EXISTS "BestaetigtVon" varchar(100);
