/* =====================================================================================
   baudorf-crm — Daten aus crm-daten.ndjson (05_export_postgres.ps1) laden
   Im Verzeichnis der Datei ausführen, in EINER Transaktion:
     cd /pfad/zum/export && runuser -u postgres -- psql -v ON_ERROR_STOP=1 -1 -d baudorf-crm -f 06_postgres_load.sql
   Erwartet leere Tabellen (frisch angelegt mit 04_postgres_schema.sql).
   ===================================================================================== */
SET ROLE baudorf_crm;

CREATE TEMP TABLE _zeile (j jsonb NOT NULL);
-- CSV-Modus mit Steuerzeichen als Trenner/Quote: jede Zeile wird unverändert als JSON gelesen
\copy _zeile (j) FROM 'crm-daten.ndjson' WITH (FORMAT csv, QUOTE E'\x01', DELIMITER E'\x02')

DO $$
DECLARE
    tabellen text[] := ARRAY[
        'ref.Kontaktrolle', 'ref.Merkmal', 'ref.Quelle', 'ref.Objektart', 'ref.Nutzungsart', 'ref.Objektstatus',
        'ref.Dealphase', 'ref.Absagegrund', 'ref.Aktivitaetskategorie', 'ref.Postleitzahl',
        'crm.Kontakt', 'crm.Kommunikation', 'crm.Adresse', 'crm.KontaktRolle', 'crm.KontaktMerkmal', 'crm.KontaktBeziehung',
        'crm.Suchprofil', 'crm.SuchprofilMerkmal', 'crm.SuchprofilObjektart',
        'crm.Objekt', 'crm.Energieausweis', 'crm.ObjektKontakt', 'crm.ObjektMerkmal', 'crm.ObjektZielgruppe',
        'crm.Deal', 'crm.Aktivitaet', 'crm.Datei', 'crm.Verlauf',
        'mig.Quelldatensatz', 'mig.IdZuordnung'];
    t text; sch text; tab text; ziel text; spalten text; werte text; n bigint; quelle bigint; idspalte text; maxid bigint;
BEGIN
    IF EXISTS (SELECT 1 FROM _zeile WHERE NOT (j->>'t' = ANY (tabellen))) THEN
        RAISE EXCEPTION 'Unbekannte Tabelle in der Exportdatei: %', (SELECT j->>'t' FROM _zeile WHERE NOT (j->>'t' = ANY (tabellen)) LIMIT 1);
    END IF;
    FOREACH t IN ARRAY tabellen LOOP
        sch := split_part(t, '.', 1); tab := split_part(t, '.', 2);
        ziel := format('%I.%I', sch, tab);
        -- alle nicht berechneten Spalten
        SELECT string_agg(format('%I', column_name), ', ' ORDER BY ordinal_position),
               string_agg(format('r.%I', column_name), ', ' ORDER BY ordinal_position)
          INTO spalten, werte
          FROM information_schema.columns
         WHERE table_schema = sch AND table_name = tab AND is_generated = 'NEVER';
        EXECUTE format('INSERT INTO %s (%s) OVERRIDING SYSTEM VALUE SELECT %s FROM _zeile z, jsonb_populate_record(NULL::%s, z.j->''r'') r WHERE z.j->>''t'' = %L',
                       ziel, spalten, werte, ziel, t);
        GET DIAGNOSTICS n = ROW_COUNT;
        SELECT count(*) INTO quelle FROM _zeile WHERE j->>'t' = t;
        IF n <> quelle THEN RAISE EXCEPTION '%: % von % Zeilen geladen', t, n, quelle; END IF;
        -- Identitätsfolge hinter den höchsten übernommenen Wert setzen
        SELECT column_name INTO idspalte FROM information_schema.columns
         WHERE table_schema = sch AND table_name = tab AND is_identity = 'YES';
        IF idspalte IS NOT NULL THEN
            EXECUTE format('SELECT max(%I) FROM %s', idspalte, ziel) INTO maxid;
            PERFORM setval(pg_get_serial_sequence(ziel, idspalte), COALESCE(maxid, 0) + 1, false);
        END IF;
        RAISE NOTICE '% %', rpad(t, 28), n;
    END LOOP;
END $$;

RESET ROLE;
