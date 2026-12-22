/* =====================================================================================
   BaudorfCRM — Prüfung der Übernahme und Abschluss
   Teil 1 liest nur. Teil 2 entfernt die Hilfstabellen/-funktionen der Übernahme,
   aber nur, wenn keine Prüfung einen Fehler meldet.
   ===================================================================================== */
USE BaudorfCRM;
SET NOCOUNT ON;
DECLARE @fehler TABLE (Pruefung nvarchar(200), Anzahl int);

PRINT '=== 1) Jede Quellzeile im Protokoll? (Altsystem vs. mig.Quelldatensatz) ===';
DECLARE @t TABLE (Tabelle sysname, Quelle int, Protokoll int);
DECLARE @tab sysname, @n int, @sql nvarchar(max);
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT DISTINCT Quelltabelle FROM mig.Quelldatensatz;
OPEN c; FETCH NEXT FROM c INTO @tab;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @n = COUNT(*) FROM BauDorf.dbo.' + QUOTENAME(@tab);
    EXEC sp_executesql @sql, N'@n int OUTPUT', @n OUTPUT;
    INSERT @t SELECT @tab, @n, COUNT(*) FROM mig.Quelldatensatz WHERE Quelltabelle = @tab;
    FETCH NEXT FROM c INTO @tab;
END
CLOSE c; DEALLOCATE c;
SELECT Tabelle, Quelle, Protokoll, CASE WHEN Quelle = Protokoll THEN 'OK' ELSE 'FEHLT' END Ergebnis FROM @t WHERE Quelle > 0 ORDER BY Tabelle;
INSERT @fehler SELECT 'Protokoll unvollständig: ' + Tabelle, Quelle - Protokoll FROM @t WHERE Quelle <> Protokoll;

PRINT '=== 2) Tabellen im Altsystem ohne Protokoll (Sicherungskopien bleiben in BauDorf) ===';
SELECT o.name Tabelle, SUM(p.rows) Zeilen
FROM BauDorf.sys.tables o JOIN BauDorf.sys.partitions p ON p.object_id = o.object_id AND p.index_id IN (0, 1)
WHERE o.name COLLATE DATABASE_DEFAULT NOT IN (SELECT Quelltabelle FROM mig.Quelldatensatz)
GROUP BY o.name HAVING SUM(p.rows) > 0 ORDER BY o.name;

PRINT '=== 3) Behandlung je Tabelle ===';
SELECT Quelltabelle, Behandlung, Begruendung, COUNT(*) Zeilen FROM mig.Quelldatensatz
WHERE Behandlung <> N'übernommen' OR Quelltabelle IN ('Kunden_Backup','Kunden_Neu','KundenListe','KundenIcerial','KundenPLZundStr','BULK$','Tabelle1')
GROUP BY Quelltabelle, Behandlung, Begruendung ORDER BY Quelltabelle, Behandlung;

PRINT '=== 4) Übernommene Datensätze: Quelle vs. Ziel ===';
DECLARE @v TABLE (Bereich nvarchar(100), Quelle int, Ziel int);
INSERT @v
SELECT 'Kontakte (Kunden)', (SELECT COUNT(*) FROM mig.Quelldatensatz WHERE Quelltabelle = 'Kunden' AND Behandlung = N'übernommen'), (SELECT COUNT(*) FROM crm.Kontakt WHERE AltQuelle = 'Kunden')
UNION ALL SELECT 'Kontakte (Kunden_Backup)', (SELECT COUNT(*) FROM mig.Quelldatensatz WHERE Quelltabelle = 'Kunden_Backup' AND Behandlung = N'übernommen'), (SELECT COUNT(*) FROM crm.Kontakt WHERE AltQuelle = 'Kunden_Backup')
UNION ALL SELECT 'Kontakte (Importtabellen)', (SELECT COUNT(*) FROM mig.Quelldatensatz WHERE Quelltabelle IN ('Kunden_Neu','KundenListe','KundenIcerial','KundenPLZundStr','BULK$','Tabelle1') AND Behandlung = N'übernommen'),
                                              (SELECT COUNT(*) FROM crm.Kontakt WHERE AltQuelle IN ('Kunden_Neu','KundenListe','KundenIcerial','KundenPLZundStr','BULK$','Tabelle1'))
UNION ALL SELECT 'Objekte', (SELECT COUNT(*) FROM mig.Quelldatensatz WHERE Quelltabelle = 'Objekt2' AND Behandlung = N'übernommen'), (SELECT COUNT(*) FROM crm.Objekt)
UNION ALL SELECT 'Aufgaben', (SELECT COUNT(*) FROM BauDorf.dbo.Aufgaben), (SELECT COUNT(*) FROM crm.Aktivitaet WHERE AltQuelle = 'Aufgaben')
UNION ALL SELECT 'Suchprofile', (SELECT COUNT(*) FROM BauDorf.dbo.KundeSuchprofil), (SELECT COUNT(*) FROM crm.Suchprofil WHERE AltQuelle = 'KundeSuchprofil')
UNION ALL SELECT 'Objekt-Termine', (SELECT COUNT(*) FROM BauDorf.dbo.Objekt2Aktivitaet), (SELECT COUNT(*) FROM crm.Aktivitaet WHERE AltQuelle = 'Objekt2Aktivitaet')
UNION ALL SELECT 'Kalendertermine (aktuell)', (SELECT COUNT(*) FROM mig.Quelldatensatz WHERE Quelltabelle = 'ObjektTermine' AND Behandlung = N'übernommen'), (SELECT COUNT(*) FROM crm.Aktivitaet WHERE AltQuelle = 'ObjektTermine')
UNION ALL SELECT 'Wiedervorlagen', (SELECT COUNT(*) FROM BauDorf.dbo.Wiedervorlage), (SELECT COUNT(*) FROM crm.Aktivitaet WHERE AltQuelle = 'Wiedervorlage')
UNION ALL SELECT 'Objekt-Historie', (SELECT COUNT(*) FROM BauDorf.dbo.Objekt2Historie), (SELECT COUNT(*) FROM crm.Verlauf)
UNION ALL SELECT 'Objekt-Medien', (SELECT COUNT(*) FROM BauDorf.dbo.Objekt2Medien), (SELECT COUNT(*) FROM crm.Datei)
UNION ALL SELECT 'Kontakt-Objekt-Verknüpfungen', (SELECT COUNT(*) FROM BauDorf.dbo.KundeObjektLink),
                 (SELECT COUNT(*) FROM BauDorf.dbo.KundeObjektLink l JOIN crm.Objekt o ON o.AltId = l.Objekt2ID JOIN mig.IdZuordnung z ON z.Quelltabelle = 'Kunden' AND z.QuellId = l.KundeID
                  JOIN crm.ObjektKontakt ok ON ok.ObjektId = o.Id AND ok.KontaktId = z.ZielId);
SELECT Bereich, Quelle, Ziel, CASE WHEN Quelle = Ziel THEN 'OK' ELSE 'FEHLT' END Ergebnis FROM @v;
INSERT @fehler SELECT 'Anzahl abweichend: ' + Bereich, Quelle - Ziel FROM @v WHERE Quelle <> Ziel;

PRINT '=== 5) Verknüpfungen aus dem Altsystem vorhanden? ===';
INSERT @fehler
SELECT 'Aufgabe ohne Kontakt', COUNT(*) FROM BauDorf.dbo.Aufgaben a JOIN crm.Aktivitaet x ON x.AltQuelle = 'Aufgaben' AND x.AltId = a.AufgabeID WHERE a.KundeID IS NOT NULL AND x.KontaktId IS NULL
UNION ALL SELECT 'Aufgabe ohne Objekt', COUNT(*) FROM BauDorf.dbo.Aufgaben a JOIN crm.Aktivitaet x ON x.AltQuelle = 'Aufgaben' AND x.AltId = a.AufgabeID WHERE a.Objekt2ID IS NOT NULL AND x.ObjektId IS NULL
UNION ALL SELECT 'Objekt ohne Status', COUNT(*) FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt x ON x.AltId = o.Objekt2ID WHERE NULLIF(LTRIM(o.Status), '') IS NOT NULL AND x.ObjektstatusId IS NULL
UNION ALL SELECT 'Person mit Firma, aber ohne Unternehmen', COUNT(*) FROM mig.KundenQuelle k JOIN mig.IdZuordnung z ON z.QuellId = CASE WHEN k.KundeID >= 1000000 THEN k.KundeID % 1000000 ELSE k.KundeID END AND z.Quelltabelle = k.Herkunft
    JOIN crm.Kontakt c ON c.Id = z.ZielId WHERE c.Kontaktart = 'Person' AND mig.fnFirma(k.Firma) IS NOT NULL AND c.FirmaId IS NULL
UNION ALL SELECT 'Kunden-Merkmal fehlt (an Person oder Firma)', COUNT(*) FROM BauDorf.dbo.KundeMerkmalLink l JOIN BauDorf.dbo.tblMerkmalKontakt m ON m.MerkmalID = l.MerkmalID
    JOIN mig.IdZuordnung z ON z.Quelltabelle = 'Kunden' AND z.QuellId = l.KundeID JOIN crm.Kontakt c ON c.Id = z.ZielId
    WHERE NOT EXISTS (SELECT 1 FROM crm.KontaktMerkmal km JOIN ref.Merkmal r ON r.Id = km.MerkmalId WHERE km.KontaktId IN (c.Id, c.FirmaId) AND r.Name = m.Name)
UNION ALL SELECT 'Suchprofil-Merkmal fehlt', COUNT(*) FROM BauDorf.dbo.KundeSuchprofil s CROSS APPLY STRING_SPLIT(s.Merkmale, ',') t
    JOIN crm.Suchprofil p ON p.AltQuelle = 'KundeSuchprofil' AND p.AltId = s.SuchprofilID
    WHERE LTRIM(RTRIM(t.value)) <> '' AND NOT EXISTS (SELECT 1 FROM crm.SuchprofilMerkmal m JOIN ref.Merkmal r ON r.Id = m.MerkmalId WHERE m.SuchprofilId = p.Id AND r.Name = LTRIM(RTRIM(t.value)));

PRINT '=== 6) Inhalte: jeder Telefon-/Web-/E-Mail-Wert und jede Notiz im Ziel auffindbar? ===';
;WITH w AS (
    SELECT v.Wert FROM mig.KundenQuelle k
    CROSS APPLY (VALUES (k.Telefon),(k.Mobil),(k.BueroTelefon),(k.BueroMobil),(k.Homepage),(k.Webseite2),
        (k.Ansprechpartner1Telefon),(k.Ansprechpartner2Telefon),(k.Ansprechpartner3Telefon)) v(Wert)
    WHERE mig.fnLeer(v.Wert) IS NOT NULL)
INSERT @fehler SELECT 'Telefon/Webseite nicht gefunden', COUNT(*) FROM w
WHERE NOT EXISTS (SELECT 1 FROM crm.Kommunikation c WHERE c.Wert = LEFT(mig.fnLeer(w.Wert), 400));
;WITH w AS (
    SELECT v.Wert FROM mig.KundenQuelle k
    CROSS APPLY (VALUES (k.Email),(k.Ansprechpartner1Email),(k.Ansprechpartner2Email),(k.Ansprechpartner3Email)) v(Wert)
    WHERE mig.fnLeer(v.Wert) IS NOT NULL)
INSERT @fehler SELECT 'E-Mail nicht gefunden', COUNT(*) FROM w CROSS APPLY mig.fnEmails(w.Wert) e
WHERE NOT EXISTS (SELECT 1 FROM crm.Kommunikation c WHERE c.Wert = e.Email);
INSERT @fehler SELECT 'Notiz/Anmerkung nicht gefunden', COUNT(*)
FROM mig.KundenQuelle k CROSS APPLY (VALUES (k.Notizen),(k.Anmerkung)) v(t)
WHERE mig.fnLeer(v.t) IS NOT NULL AND NOT EXISTS (SELECT 1 FROM crm.Aktivitaet a WHERE a.Typ = 'Notiz' AND a.Beschreibung = mig.fnLeer(v.t));
INSERT @fehler SELECT 'Objekt-Notiz/Beschreibung nicht gefunden', COUNT(*)
FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt x ON x.AltId = o.Objekt2ID
WHERE (mig.fnLeer(o.InterneNotiz) IS NOT NULL AND CHARINDEX(mig.fnLeer(o.InterneNotiz), ISNULL(x.InterneNotiz, '')) = 0)
   OR (mig.fnLeer(o.Objektbeschreibung) IS NOT NULL AND x.Objektbeschreibung IS NULL);

SELECT Pruefung, Anzahl, CASE WHEN Anzahl = 0 THEN 'OK' ELSE 'FEHLER' END Ergebnis FROM @fehler;

PRINT '=== 7) Zielbestand ===';
SELECT s.name + '.' + t.name Tabelle, SUM(p.rows) Zeilen,
       (SELECT COUNT(*) FROM sys.columns c WHERE c.object_id = t.object_id) Spalten
FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
WHERE s.name IN ('crm', 'ref', 'mig') GROUP BY s.name, t.name, t.object_id ORDER BY s.name, t.name;
SELECT Kontaktart, CASE WHEN FirmaId IS NULL THEN 'ohne Firma' ELSE 'mit Firma' END Zuordnung, COUNT(*) Anzahl FROM crm.Kontakt GROUP BY Kontaktart, CASE WHEN FirmaId IS NULL THEN 'ohne Firma' ELSE 'mit Firma' END;
SELECT Typ, AltQuelle, COUNT(*) Anzahl FROM crm.Aktivitaet GROUP BY Typ, AltQuelle ORDER BY Typ, AltQuelle;

/* =====================================================================================
   Teil 2: Aufräumen (nur ohne Fehler)
   ===================================================================================== */
IF EXISTS (SELECT 1 FROM @fehler WHERE Anzahl <> 0)
BEGIN
    PRINT 'PRÜFUNG MIT FEHLERN – Hilfstabellen bleiben zur Analyse erhalten.';
    RETURN;
END
DROP TABLE IF EXISTS mig.KundenQuelle, mig.ImportZeile, mig.ImportAuswahl;
DROP FUNCTION IF EXISTS mig.fnJsonLeer, mig.fnPlzOrt, mig.fnEmails, mig.fnNameZerlegen, mig.fnDatum, mig.fnFirma, mig.fnLeer;
PRINT 'Prüfung ohne Fehler – Hilfstabellen und -funktionen entfernt.';
