/* =====================================================================================
   baudorf (Website): Anfragen aus der Zeit vor der CRM-Anbindung in den Postausgang stellen.
   Die Website übergibt sie danach selbst ans CRM, wie ein neues Formular. Es geht keine E-Mail hinaus.
   Mehrfach ausführbar: der Schlüssel ergibt sich aus der Nummer, das CRM nimmt jeden nur einmal an.
     runuser -u postgres -- psql -v ON_ERROR_STOP=1 -1 -d baudorf -f 09_alte_anfragen.sql
   ===================================================================================== */
INSERT INTO "EingangAusgang" ("Schluessel", "Art", "Nutzlast", "ErstelltAm", "NaechsterVersuchAm", "Versuche")
SELECT k.id, k.art, jsonb_strip_nulls(jsonb_build_object(
        'schluessel', k.id, 'art', k.art, 'vorname', l."Vorname", 'nachname', l."Nachname", 'firma', l."Firma", 'email', l."Email", 'telefon', l."Telefon",
        'strasse', l."Strasse", 'plz', l."Plz", 'ort', l."Ort", 'betreff', coalesce(p."Titel", i.name), 'nachricht', l."Nachricht",
        'felder', jsonb_build_array(jsonb_build_object('name', 'Interesse', 'wert', i.name))
            || CASE WHEN p."Id" IS NULL THEN '[]'::jsonb ELSE jsonb_build_array(jsonb_build_object('name', 'Objekt', 'wert', p."Titel")) END,
        'link', 'https://baudorf.de/Immobilien/Details/' || p."Slug", 'sprache', 'de',
        'datenschutzAm', CASE WHEN l."DsgvoAkzeptiert" THEN to_char(l."CreatedAt" AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS"Z"') END,
        'erstelltAm', to_char(l."CreatedAt" AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS"Z"')))::text,
       now(), now(), 0
FROM "Leads" l
LEFT JOIN "Properties" p ON p."Id" = l."PropertyId"
CROSS JOIN LATERAL (SELECT (ARRAY['Käufer – Privatinvestor', 'Käufer – Family Office', 'Käufer – Institutioneller Investor', 'Verkäufer – Bestandshalter',
    'Verkäufer – Projektentwickler', 'Immobilienbewertung', 'Kaufbegleitung', 'Tippgeber', 'Karriere', 'Sonstiges'])[l."Interesse" + 1] AS name) i
CROSS JOIN LATERAL (SELECT md5('baudorf-lead-' || l."Id")::uuid AS id, CASE WHEN p."Id" IS NULL THEN 'Anfrage' ELSE 'Objektanfrage' END AS art) k
WHERE l."CreatedAt" < '2026-12-26 08:00:00+00' -- ab hier gehen Formulare direkt ans CRM
ON CONFLICT ("Schluessel") DO NOTHING;
