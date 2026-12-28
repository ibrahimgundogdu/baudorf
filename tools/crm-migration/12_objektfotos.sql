/* =====================================================================================
   baudorf-crm: Objekt mit seinem Inserat auf baudorf.de verbinden. Von dort kommen die Fotos.
   Mehrfach ausführbar. Auf dem Server, als postgres:
     runuser -u postgres -- psql -v ON_ERROR_STOP=1 -1 -d baudorf-crm -c 'SET ROLE baudorf_crm' -f 12_objektfotos.sql
   (Entwicklung: als baudorf_dev in baudorf_crm_dev, ohne SET ROLE.)
   ===================================================================================== */

-- "Properties"."Id" in der Datenbank der Website, deshalb ohne Fremdschlüssel.
ALTER TABLE crm."Objekt" ADD COLUMN IF NOT EXISTS "InseratId" int;
