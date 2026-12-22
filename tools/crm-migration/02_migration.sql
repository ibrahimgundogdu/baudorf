/* =====================================================================================
   BaudorfCRM — Datenübernahme aus "BauDorf" (Altsystem) in das bereinigte Modell (V2).
   Liest NUR aus BauDorf. Die eigentliche Übernahme läuft in einer Transaktion.
   Voraussetzung: 01_schema.sql. Danach: 03_pruefung.sql (prüft und räumt Hilfstabellen auf).

   Quellen der Kontakte
   - Kunden (aktuell), ohne 6 Testkontakte
   - Kunden_Backup: nur Datensätze, die in Kunden weder per E-Mail noch per Name vorkommen
   - Importtabellen (Kunden_Neu, KundenListe, KundenIcerial, KundenPLZundStr, BULK$, Tabelle1):
     nur Datensätze, die nirgends vorhanden sind; untereinander dedupliziert
   Nicht übernommen (nur im Protokoll): Demo-Objekte "Müster Projekt", Demo-Projekt,
   Testdaten des alten Objektmodells, Zugangsdaten.
   ===================================================================================== */
USE BaudorfCRM;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET LANGUAGE us_english;   -- Altdaten enthalten Datumstexte wie "Nov 17 2006 12:00AM"
GO

/* =====================================================================================
   Hilfsfunktionen
   ===================================================================================== */
CREATE OR ALTER FUNCTION mig.fnLeer(@s nvarchar(max)) RETURNS nvarchar(max) AS
BEGIN
    -- Leertext und das Wort "NULL" (aus Excel-Importen als Text übernommen) gelten als leer.
    DECLARE @v nvarchar(max) = NULLIF(LTRIM(RTRIM(REPLACE(REPLACE(REPLACE(@s, NCHAR(160), N' '), CHAR(13), N''), CHAR(9), N' '))), N'');
    RETURN CASE WHEN @v = N'NULL' THEN NULL ELSE @v END;
END
GO
CREATE OR ALTER FUNCTION mig.fnFirma(@s nvarchar(max)) RETURNS nvarchar(300) AS
BEGIN
    DECLARE @v nvarchar(max) = mig.fnLeer(REPLACE(REPLACE(@s, CHAR(10), N' '), CHAR(13), N' '));
    WHILE CHARINDEX(N'  ', @v) > 0 SET @v = REPLACE(@v, N'  ', N' ');
    -- Reine Zahl (z. B. Excel-Datumswert "46060,925694") ist kein Firmenname.
    IF TRY_CAST(REPLACE(@v, N',', N'.') AS float) IS NOT NULL RETURN NULL;
    RETURN LEFT(@v, 300);
END
GO
CREATE OR ALTER FUNCTION mig.fnDatum(@s nvarchar(100)) RETURNS datetime AS
BEGIN
    DECLARE @v nvarchar(100) = mig.fnLeer(@s);
    SET @v = REPLACE(REPLACE(REPLACE(REPLACE(@v, N'Mär', N'Mar'), N'Mai', N'May'), N'Okt', N'Oct'), N'Dez', N'Dec');
    RETURN TRY_CONVERT(datetime, @v);
END
GO
CREATE OR ALTER FUNCTION mig.fnNameZerlegen(@name nvarchar(400))
RETURNS @r TABLE (Anrede nvarchar(20), Titel nvarchar(40), Vorname nvarchar(150), Nachname nvarchar(150))
AS
BEGIN
    DECLARE @s nvarchar(400) = mig.fnLeer(@name), @anrede nvarchar(20), @titel nvarchar(40), @nach nvarchar(150), @vor nvarchar(150);
    IF @s IS NULL RETURN;
    WHILE CHARINDEX(N'  ', @s) > 0 SET @s = REPLACE(@s, N'  ', N' ');
    IF @s LIKE N'Herr %' BEGIN SET @anrede = N'Herr'; SET @s = LTRIM(SUBSTRING(@s, 6, 400)); END
    ELSE IF @s LIKE N'Frau %' BEGIN SET @anrede = N'Frau'; SET @s = LTRIM(SUBSTRING(@s, 6, 400)); END
    IF @s LIKE N'Prof. Dr. %' BEGIN SET @titel = N'Prof. Dr.'; SET @s = LTRIM(SUBSTRING(@s, 11, 400)); END
    ELSE IF @s LIKE N'Dr. %' BEGIN SET @titel = N'Dr.'; SET @s = LTRIM(SUBSTRING(@s, 5, 400)); END
    ELSE IF @s LIKE N'Prof. %' BEGIN SET @titel = N'Prof.'; SET @s = LTRIM(SUBSTRING(@s, 7, 400)); END
    IF CHARINDEX(N' ', @s) = 0 SET @nach = @s;
    ELSE
    BEGIN
        SET @nach = RIGHT(@s, CHARINDEX(N' ', REVERSE(@s)) - 1);
        SET @vor = mig.fnLeer(LEFT(@s, LEN(@s) - LEN(@nach)));
    END
    INSERT @r VALUES (@anrede, @titel, @vor, @nach);
    RETURN;
END
GO
CREATE OR ALTER FUNCTION mig.fnEmails(@s nvarchar(max))
RETURNS @r TABLE (Nr int, Email nvarchar(400))
AS
BEGIN
    -- "a@x.de; b@y.de" / "a@x.de oder b@y.de" → einzelne Zeilen. Enthält ein Teil kein '@' (z. B. "oder"),
    -- wird er verworfen; enthält KEIN Teil ein '@', bleibt der Originalwert erhalten.
    DECLARE @v nvarchar(max) = mig.fnLeer(@s);
    IF @v IS NULL RETURN;
    DECLARE @t TABLE (Nr int, Teil nvarchar(400));
    INSERT @t SELECT ordinal, LEFT(LTRIM(RTRIM(value)), 400)
    FROM STRING_SPLIT(REPLACE(REPLACE(REPLACE(REPLACE(@v, N',', N';'), N' ', N';'), CHAR(10), N';'), CHAR(13), N';'), N';', 1)
    WHERE LTRIM(value) <> N'';
    IF NOT EXISTS (SELECT 1 FROM @t WHERE Teil LIKE N'%@%')
        INSERT @r VALUES (1, LEFT(@v, 400));
    ELSE
        INSERT @r SELECT ROW_NUMBER() OVER (ORDER BY MIN(Nr)), Teil FROM @t WHERE Teil LIKE N'%@%' GROUP BY Teil;
    RETURN;
END
GO
CREATE OR ALTER FUNCTION mig.fnPlzOrt(@s nvarchar(400)) RETURNS TABLE AS RETURN
    SELECT CASE WHEN v LIKE N'[0-9][0-9][0-9][0-9][0-9] %' THEN LEFT(v, 5)
                WHEN v LIKE N'[0-9][0-9][0-9][0-9] %' THEN LEFT(v, 4) END Plz,
           CASE WHEN v LIKE N'[0-9][0-9][0-9][0-9][0-9] %' THEN mig.fnLeer(SUBSTRING(v, 6, 400))
                WHEN v LIKE N'[0-9][0-9][0-9][0-9] %' THEN mig.fnLeer(SUBSTRING(v, 5, 400))
                ELSE v END Ort
    FROM (SELECT mig.fnLeer(@s) v) x;
GO
-- Ist ein JSON-Wert "leer" (Leertext, false, 0)? Für Restwert-Notizen.
CREATE OR ALTER FUNCTION mig.fnJsonLeer(@wert nvarchar(max), @typ int) RETURNS bit AS
BEGIN
    RETURN CASE WHEN @typ = 0 THEN 1
                WHEN @typ = 1 AND mig.fnLeer(@wert) IS NULL THEN 1
                WHEN @typ = 3 AND @wert = N'false' THEN 1
                WHEN @typ = 2 AND TRY_CAST(@wert AS float) = 0 THEN 1
                WHEN @typ = 1 AND mig.fnLeer(@wert) IN (N'0', N'false', N'False') THEN 1
                ELSE 0 END;
END
GO

/* =====================================================================================
   1) Arbeitstabelle der Kontaktquellen: mig.KundenQuelle (Struktur wie Kunden + Herkunft)
   ===================================================================================== */
DROP TABLE IF EXISTS mig.KundenQuelle, mig.ImportZeile, mig.ImportAuswahl;
SELECT * INTO mig.KundenQuelle FROM BauDorf.dbo.Kunden WHERE 1 = 0;
ALTER TABLE mig.KundenQuelle ADD Herkunft nvarchar(30) NOT NULL CONSTRAINT DF_KundenQuelle_Herkunft DEFAULT N'Kunden';
GO
DECLARE @alter nvarchar(max);
SELECT @alter = STRING_AGG(CAST(N'ALTER TABLE mig.KundenQuelle ALTER COLUMN ' + QUOTENAME(c.name) + N' '
        + t.name + CASE WHEN t.name IN (N'nvarchar', N'varchar', N'nchar', N'char', N'varbinary')
                        THEN N'(' + CASE WHEN c.max_length = -1 THEN N'max'
                                         ELSE CAST(CASE WHEN t.name LIKE N'n%' THEN c.max_length / 2 ELSE c.max_length END AS nvarchar(10)) END + N')'
                        WHEN t.name IN (N'decimal', N'numeric') THEN N'(' + CAST(c.precision AS nvarchar(5)) + N',' + CAST(c.scale AS nvarchar(5)) + N')'
                        ELSE N'' END
        + CASE WHEN t.name IN (N'nvarchar', N'varchar', N'nchar', N'char') THEN N' COLLATE DATABASE_DEFAULT' ELSE N'' END
        + N' NULL;' AS nvarchar(max)), CHAR(10))
FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'mig.KundenQuelle') AND c.is_identity = 0 AND c.name <> N'Herkunft'
  AND (c.is_nullable = 0 OR t.name IN (N'nvarchar', N'varchar', N'nchar', N'char'));
IF @alter IS NOT NULL EXEC sp_executesql @alter;
GO
/* ---------- Kunden + Kunden_Backup ---------- */
DECLARE @alle nvarchar(max), @gemeinsam nvarchar(max), @sql nvarchar(max);
SELECT @alle = STRING_AGG(QUOTENAME(name), N', ') WITHIN GROUP (ORDER BY column_id)
FROM BauDorf.sys.columns WHERE object_id = OBJECT_ID(N'BauDorf.dbo.Kunden');
SELECT @gemeinsam = STRING_AGG(QUOTENAME(k.name), N', ') WITHIN GROUP (ORDER BY k.column_id)
FROM BauDorf.sys.columns k
JOIN BauDorf.sys.columns b ON b.object_id = OBJECT_ID(N'BauDorf.dbo.Kunden_Backup') AND b.name = k.name
WHERE k.object_id = OBJECT_ID(N'BauDorf.dbo.Kunden');

SET @sql = N'SET IDENTITY_INSERT mig.KundenQuelle ON;
INSERT mig.KundenQuelle (' + @alle + N', Herkunft) SELECT ' + @alle + N', N''Kunden'' FROM BauDorf.dbo.Kunden
WHERE KundeID NOT IN (6314, 6315, 6316, 6414, 6415, 6416);  -- Testkontakte (example.com / test.de)
INSERT mig.KundenQuelle (' + @gemeinsam + N', Str, PLZ, Ort, Herkunft)
SELECT ' + REPLACE(@gemeinsam, N'[', N'b.[') + N', mig.fnLeer(b.Anschrift), po.Plz, po.Ort, N''Kunden_Backup''
FROM BauDorf.dbo.Kunden_Backup b
OUTER APPLY mig.fnPlzOrt(b.AnschriftOrt) po
WHERE b.KundeID NOT IN (4180, 4181, 4182)  -- Testkontakte vom 10.02.2026 (erfundene Namen/Nummern)
  AND NOT EXISTS (SELECT 1 FROM BauDorf.dbo.Kunden k
                  WHERE (ISNULL(b.Email, N'''') <> N'''' AND k.Email = b.Email)
                     OR (b.Adresse LIKE N''%@%'' AND k.Email = LTRIM(RTRIM(b.Adresse)))  -- verrutschte Spalten
                     OR (ISNULL(b.Nachname, N'''') <> N'''' AND k.Nachname = b.Nachname AND ISNULL(k.Vorname, N'''') = ISNULL(b.Vorname, N'''')));
SET IDENTITY_INSERT mig.KundenQuelle OFF;';
EXEC sp_executesql @sql;
GO

/* ---------- Importtabellen: einmal als JSON einlesen (stabile Zeilennummern) ---------- */
CREATE TABLE mig.ImportZeile (
    Tab sysname NOT NULL, Prio int NOT NULL, Nr int NOT NULL, Daten nvarchar(max) NOT NULL,
    CONSTRAINT PK_ImportZeile PRIMARY KEY (Tab, Nr));
INSERT mig.ImportZeile SELECT N'Kunden_Neu', 1, ROW_NUMBER() OVER (ORDER BY s.KundeID), (SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) FROM BauDorf.dbo.Kunden_Neu s;
INSERT mig.ImportZeile SELECT N'KundenListe', 2, ROW_NUMBER() OVER (ORDER BY s.KundeID), (SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) FROM BauDorf.dbo.KundenListe s;
INSERT mig.ImportZeile SELECT N'KundenIcerial', 3, ROW_NUMBER() OVER (ORDER BY s.ID), (SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) FROM BauDorf.dbo.KundenIcerial s;
INSERT mig.ImportZeile SELECT N'KundenPLZundStr', 4, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)), (SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) FROM BauDorf.dbo.KundenPLZundStr s;
INSERT mig.ImportZeile SELECT N'BULK$', 5, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)), (SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) FROM BauDorf.dbo.[BULK$] s;
INSERT mig.ImportZeile SELECT N'Tabelle1', 6, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)), (SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) FROM BauDorf.dbo.Tabelle1 s;

CREATE TABLE mig.ImportAuswahl (
    Tab sysname NOT NULL, Nr int NOT NULL, Prio int NOT NULL,
    Firma nvarchar(300) NULL, Email nvarchar(max) NULL, Vorname nvarchar(300) NULL, Nachname nvarchar(300) NULL,
    Behandlung nvarchar(20) NULL, Begruendung nvarchar(400) NULL,
    CONSTRAINT PK_ImportAuswahl PRIMARY KEY (Tab, Nr));
INSERT mig.ImportAuswahl (Tab, Nr, Prio, Firma, Email, Vorname, Nachname)
SELECT Tab, Nr, Prio, mig.fnFirma(JSON_VALUE(Daten, '$.Firma')),
       mig.fnLeer(COALESCE(JSON_VALUE(Daten, '$.Email'), JSON_VALUE(Daten, '$.Mail'))),
       mig.fnLeer(JSON_VALUE(Daten, '$.Vorname')), mig.fnLeer(JSON_VALUE(Daten, '$.Nachname'))
FROM mig.ImportZeile;

-- Vorhandene Schlüssel (Kunden + Backup)
DROP TABLE IF EXISTS #em, #nm, #fi;
CREATE TABLE #em (e nvarchar(400) COLLATE DATABASE_DEFAULT PRIMARY KEY WITH (IGNORE_DUP_KEY = ON));
CREATE TABLE #nm (n nvarchar(450) COLLATE DATABASE_DEFAULT PRIMARY KEY WITH (IGNORE_DUP_KEY = ON));
CREATE TABLE #fi (f nvarchar(300) COLLATE DATABASE_DEFAULT PRIMARY KEY WITH (IGNORE_DUP_KEY = ON));
INSERT #em SELECT LOWER(e.Email) FROM mig.KundenQuelle k
CROSS APPLY (VALUES (k.Email), (k.Ansprechpartner1Email), (k.Ansprechpartner2Email), (k.Ansprechpartner3Email)) v(x)
CROSS APPLY mig.fnEmails(v.x) e WHERE e.Email LIKE N'%@%';
INSERT #nm SELECT LEFT(LOWER(CONCAT(mig.fnLeer(Vorname), N'|', mig.fnLeer(Nachname))), 450) FROM mig.KundenQuelle WHERE mig.fnLeer(Nachname) IS NOT NULL;
INSERT #fi SELECT LOWER(mig.fnFirma(Firma)) FROM mig.KundenQuelle WHERE mig.fnFirma(Firma) IS NOT NULL;

UPDATE mig.ImportAuswahl SET Behandlung = N'ausgeschlossen', Begruendung = N'Testdaten'
WHERE Email LIKE N'%@example.com%' OR Email LIKE N'%@test.de%'
   OR Email IN (SELECT b.Email COLLATE DATABASE_DEFAULT FROM BauDorf.dbo.Kunden_Backup b WHERE b.KundeID IN (4180, 4181, 4182));
UPDATE mig.ImportAuswahl SET Behandlung = N'ausgeschlossen', Begruendung = N'Unvollständig (weder Name, Firma noch E-Mail)'
WHERE Behandlung IS NULL AND COALESCE(Firma, Email, Nachname) IS NULL;
UPDATE mig.ImportAuswahl SET Behandlung = N'ausgeschlossen', Begruendung = N'Kein Kontakt (Zahl oder Überschrift statt Firmenname)'
WHERE Behandlung IS NULL AND Nachname IS NULL AND Email IS NULL
  AND (TRY_CAST(REPLACE(Firma, N',', N'.') AS float) IS NOT NULL OR Firma IN (N'Objektdaten'));
UPDATE a SET Behandlung = N'archiviert', Begruendung = N'Kontakt bereits vorhanden'
FROM mig.ImportAuswahl a
WHERE a.Behandlung IS NULL AND (
       EXISTS (SELECT 1 FROM mig.fnEmails(a.Email) e WHERE LOWER(e.Email) IN (SELECT e FROM #em))
    OR (a.Nachname IS NOT NULL AND LEFT(LOWER(CONCAT(a.Vorname, N'|', a.Nachname)), 450) IN (SELECT n FROM #nm))
    -- verrutschte Spalten: E-Mail in irgendeinem Feld der Zeile bzw. Firmenname im Feld "Anbieter"
    OR EXISTS (SELECT 1 FROM mig.ImportZeile z CROSS APPLY OPENJSON(z.Daten) j CROSS APPLY mig.fnEmails(j.value) e
               WHERE z.Tab = a.Tab AND z.Nr = a.Nr AND j.type = 1 AND j.value LIKE N'%@%'
                 AND LOWER(e.Email) COLLATE DATABASE_DEFAULT IN (SELECT e FROM #em))
    OR (a.Firma IS NULL AND a.Nachname IS NULL AND EXISTS (
            SELECT 1 FROM mig.ImportZeile z CROSS APPLY OPENJSON(z.Daten) j
            WHERE z.Tab = a.Tab AND z.Nr = a.Nr AND j.[key] COLLATE DATABASE_DEFAULT = N'Anbieter'
              AND LOWER(mig.fnFirma(j.value)) COLLATE DATABASE_DEFAULT IN (SELECT f FROM #fi)))
    OR (a.Nachname IS NULL AND a.Email IS NULL AND EXISTS (
            SELECT 1 FROM #fi f
            WHERE f.f = LOWER(a.Firma)
               OR (LEN(a.Firma) >= 8 AND LEN(f.f) >= 8
                   AND (f.f LIKE REPLACE(LOWER(a.Firma), N'[', N'[[]') + N'%' OR LOWER(a.Firma) LIKE REPLACE(f.f, N'[', N'[[]') + N'%')))));

;WITH k AS (
    SELECT a.Behandlung, a.Begruendung, a.Prio, a.Nr,
           COALESCE((SELECT TOP 1 LOWER(e.Email) FROM mig.fnEmails(a.Email) e WHERE e.Email LIKE N'%@%' ORDER BY e.Nr),
                    CASE WHEN a.Nachname IS NOT NULL THEN LOWER(CONCAT(a.Vorname, N'|', a.Nachname)) END,
                    LEFT(LOWER(a.Firma), 20)) Schluessel
    FROM mig.ImportAuswahl a WHERE a.Behandlung IS NULL),
r AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY Schluessel ORDER BY Prio, Nr) rn FROM k)
UPDATE r SET Behandlung = CASE WHEN rn = 1 THEN N'übernommen' ELSE N'archiviert' END,
             Begruendung = CASE WHEN rn = 1 THEN N'Nur in Importtabelle vorhanden – als Kontakt übernommen'
                                ELSE N'Mehrfach in den Importtabellen – nur einmal übernommen' END;
GO
/* ---------- übernommene Importzeilen → mig.KundenQuelle (Spalten gleichen Namens, typgerecht) ---------- */
DECLARE @cols nvarchar(max), @expr nvarchar(max), @sql nvarchar(max);
SELECT @cols = STRING_AGG(CAST(QUOTENAME(c.name) AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id),
       @expr = STRING_AGG(CAST(
         CASE WHEN t.name = N'bit'
                THEN N'CASE WHEN LOWER(LTRIM(v.' + QUOTENAME(c.name) + N')) IN (N''1'', N''x'', N''true'', N''ja'') THEN 1 WHEN v.' + QUOTENAME(c.name) + N' IS NULL THEN NULL ELSE 0 END'
              WHEN t.name IN (N'nvarchar', N'varchar', N'nchar', N'char')
                THEN CASE WHEN c.max_length = -1 THEN N'' ELSE N'LEFT(' END
                     + N'CASE LOWER(v.' + QUOTENAME(c.name) + N') WHEN N''true'' THEN N''1'' WHEN N''false'' THEN N''0'' ELSE v.' + QUOTENAME(c.name) + N' END'
                     + CASE WHEN c.max_length = -1 THEN N'' ELSE N', ' + CAST(CASE WHEN t.name LIKE N'n%' THEN c.max_length / 2 ELSE c.max_length END AS nvarchar(10)) + N')' END
              ELSE N'TRY_CONVERT(' + t.name + CASE WHEN t.name IN (N'decimal', N'numeric') THEN N'(' + CAST(c.precision AS nvarchar(5)) + N',' + CAST(c.scale AS nvarchar(5)) + N')' ELSE N'' END
                   + N', v.' + QUOTENAME(c.name) + N')'
         END AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id)
FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'mig.KundenQuelle') AND c.name NOT IN (N'KundeID', N'Herkunft');

-- v: alle Werte als Text, mit Spalten-Aliasen der Importtabellen
DECLARE @werte nvarchar(max);
SELECT @werte = STRING_AGG(CAST(
         CASE c.name
            WHEN N'Firma'    THEN N'mig.fnFirma(JSON_VALUE(z.Daten, ''$.Firma''))'
            WHEN N'Email'    THEN N'COALESCE(JSON_VALUE(z.Daten, ''$.Email''), JSON_VALUE(z.Daten, ''$.Mail''))'
            WHEN N'Str'      THEN N'COALESCE(JSON_VALUE(z.Daten, ''$.Str''), JSON_VALUE(z.Daten, ''$.Anschrift''))'
            WHEN N'PLZ'      THEN N'COALESCE(JSON_VALUE(z.Daten, ''$.PLZ''), (SELECT Plz FROM mig.fnPlzOrt(COALESCE(JSON_VALUE(z.Daten, ''$.AnschriftOrt''), JSON_VALUE(z.Daten, ''$."Anschrift Ort"'')))))'
            WHEN N'Ort'      THEN N'COALESCE(JSON_VALUE(z.Daten, ''$.Ort''), (SELECT Ort FROM mig.fnPlzOrt(COALESCE(JSON_VALUE(z.Daten, ''$.AnschriftOrt''), JSON_VALUE(z.Daten, ''$."Anschrift Ort"'')))))'
            WHEN N'Position' THEN N'COALESCE(JSON_VALUE(z.Daten, ''$.Position''), JSON_VALUE(z.Daten, ''$."Position "''))'
            ELSE N'(SELECT TOP 1 j.value FROM OPENJSON(z.Daten) j WHERE j.[key] = N''' + REPLACE(c.name, N'''', N'''''') + N''')'
         END + N' AS ' + QUOTENAME(c.name) AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY c.column_id)
FROM sys.columns c
WHERE c.object_id = OBJECT_ID(N'mig.KundenQuelle') AND c.name NOT IN (N'KundeID', N'Herkunft');

SET @sql = N'SET IDENTITY_INSERT mig.KundenQuelle ON;
INSERT mig.KundenQuelle (KundeID, Herkunft, ' + @cols + N')
SELECT z.Prio * 1000000 + z.Nr, z.Tab, ' + @expr + N'
FROM mig.ImportZeile z
JOIN mig.ImportAuswahl a ON a.Tab = z.Tab AND a.Nr = z.Nr AND a.Behandlung = N''übernommen''
CROSS APPLY (SELECT ' + @werte + N') v;
SET IDENTITY_INSERT mig.KundenQuelle OFF;';
EXEC sp_executesql @sql;
GO

-- Textwerte "NULL" (Excel-Importe, Sicherung) in echte NULL umwandeln, damit sie nirgends als Inhalt landen.
DECLARE @nullfix nvarchar(max);
SELECT @nullfix = STRING_AGG(CAST(N'UPDATE mig.KundenQuelle SET ' + QUOTENAME(c.name) + N' = NULL WHERE LTRIM(RTRIM(' + QUOTENAME(c.name) + N')) = N''NULL'';' AS nvarchar(max)), NCHAR(10))
FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'mig.KundenQuelle') AND t.name IN (N'nvarchar', N'varchar', N'nchar', N'char');
EXEC sp_executesql @nullfix;
GO

BEGIN TRANSACTION;

/* =====================================================================================
   A) Protokoll: jede Quellzeile als JSON (Zugangsdaten ausgenommen)
   ===================================================================================== */
DECLARE @quellen TABLE (Tabelle sysname, Behandlung nvarchar(30), Begruendung nvarchar(400));
INSERT @quellen VALUES
 (N'Kunden',N'übernommen',NULL),(N'Objekt2',N'übernommen',NULL),(N'Aufgaben',N'übernommen',NULL),
 (N'KundeSuchprofil',N'übernommen',NULL),(N'KundeMerkmalLink',N'übernommen',NULL),(N'KundeObjektLink',N'übernommen',NULL),
 (N'KundeKontaktLink',N'übernommen',NULL),(N'Objekt2Aktivitaet',N'übernommen',NULL),(N'Objekt2Historie',N'übernommen',NULL),
 (N'Objekt2Medien',N'übernommen',NULL),(N'ObjektZielgruppe',N'übernommen',NULL),(N'Wiedervorlage',N'übernommen',NULL),
 (N'tblZielgruppe',N'übernommen',NULL),(N'tblMerkmalKontakt',N'übernommen',NULL),(N'tblMerkmalObjekt',N'übernommen',NULL),
 (N'tblQuelle',N'übernommen',NULL),(N'tblObjectart',N'übernommen',NULL),(N'tblNutzung',N'übernommen',NULL),
 (N'ObjektStatus',N'übernommen',NULL),(N'Deal_Absagegruende',N'übernommen',NULL),
 (N'PLZ_Liste2',N'übernommen',NULL),(N'PLZListe',N'übernommen',N'Kreis je Postleitzahl übernommen'),
 (N'tblStatusKontakt',N'archiviert',N'Ersetzt durch Kennzeichen Archiviert/Gesperrt bzw. Rolle "Interessent"'),
 (N'Mandant',N'archiviert',N'Firmendaten der Baudorf Immobilien GmbH – kein CRM-Datensatz'),
 (N'Objekte',N'archiviert',N'Altes Objektmodell (Testdaten Feb. 2026); ersetzt durch Objekt2'),
 (N'ObjektFotos',N'archiviert',N'Altes Objektmodell (Testdaten)'),(N'ObjektDokumente',N'archiviert',N'Altes Objektmodell (Testdaten)'),
 (N'ObjektInteressenten',N'archiviert',N'Altes Objektmodell; Kunden-IDs vor der Neunummerierung'),
 (N'ObjektTelefonate',N'archiviert',N'Altes Objektmodell; Kunden-IDs vor der Neunummerierung'),
 (N'ObjektAbsagen',N'archiviert',N'Altes Objektmodell; Kunden-IDs vor der Neunummerierung'),
 (N'ObjektHistorie',N'archiviert',N'Altes Objektmodell'),(N'Expose',N'archiviert',N'Verweist auf nicht vorhandenes Objekt'),
 (N'Aenderungen',N'archiviert',N'Technisches Änderungsprotokoll des Altprogramms'),
 (N'Nutzung',N'archiviert',N'Nutzungsstatistik des Altprogramms'),(N'NutzungConfig',N'archiviert',N'Programmeinstellung'),
 (N'Users',N'archiviert',N'Benutzer des Altprogramms (ohne Passwort-Hash); Anmeldung künftig über Baudorf ID'),
 (N'EmailKonto',N'archiviert',N'Postfach-Konfiguration OHNE Passwort'),(N'EmailEinstellungen',N'archiviert',N'SMTP-Konfiguration OHNE Passwort'),
 (N'Telefonate',N'archiviert',N'leer'),(N'KontaktHistorie',N'archiviert',N'leer'),(N'KontaktMedien',N'archiviert',N'leer'),
 (N'KundenDokumente',N'archiviert',N'leer'),(N'KundeImmobilie',N'archiviert',N'leer'),(N'KundeSuchprofilDokument',N'archiviert',N'leer'),
 (N'KundeProjektLink',N'archiviert',N'leer'),(N'Objekt2Deal',N'archiviert',N'leer'),
 (N'Projekt',N'ausgeschlossen',N'Demo-/Testdaten (auf Wunsch nicht übernommen)'),
 (N'Projekt_Einheiten',N'ausgeschlossen',N'Demo-/Testdaten (auf Wunsch nicht übernommen)'),
 (N'Projekt_Deals',N'ausgeschlossen',N'Demo-/Testdaten (auf Wunsch nicht übernommen)'),
 (N'Projekt_Kontakte',N'ausgeschlossen',N'Demo-/Testdaten (auf Wunsch nicht übernommen)'),
 (N'Projekt_Aktivitaeten',N'ausgeschlossen',N'Demo-/Testdaten (auf Wunsch nicht übernommen)'),
 (N'Projekt_Historie',N'ausgeschlossen',N'Demo-/Testdaten (auf Wunsch nicht übernommen)'),
 (N'Projekt_Dokumente',N'ausgeschlossen',N'Demo-/Testdaten (auf Wunsch nicht übernommen)'),
 (N'RefreshTokens',N'ausgeschlossen',N'Sitzungs-Tokens des Altprogramms (Sicherheitsdaten)');

DECLARE @tab sysname, @beh nvarchar(30), @grund nvarchar(400), @cols nvarchar(max), @pk nvarchar(300), @sql nvarchar(max);
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT Tabelle, Behandlung, Begruendung FROM @quellen;
OPEN c; FETCH NEXT FROM c INTO @tab, @beh, @grund;
WHILE @@FETCH_STATUS = 0
BEGIN
    SELECT @cols = STRING_AGG(CAST(N's.' + QUOTENAME(col.name) AS nvarchar(max)), N', ') WITHIN GROUP (ORDER BY col.column_id)
    FROM BauDorf.sys.columns col JOIN BauDorf.sys.types ty ON ty.user_type_id = col.user_type_id
    WHERE col.object_id = OBJECT_ID(N'BauDorf.dbo.' + QUOTENAME(@tab)) AND ty.is_assembly_type = 0
      AND col.name NOT IN (N'PasswordHash', N'Passwort', N'SmtpPassword', N'Token');
    SET @pk = NULL;
    SELECT @pk = STRING_AGG(N'CAST(s.' + QUOTENAME(col.name) + N' AS nvarchar(50))', N' + N''|'' + ')
    FROM BauDorf.sys.indexes i
    JOIN BauDorf.sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    JOIN BauDorf.sys.columns col ON col.object_id = ic.object_id AND col.column_id = ic.column_id
    WHERE i.object_id = OBJECT_ID(N'BauDorf.dbo.' + QUOTENAME(@tab)) AND i.is_primary_key = 1;
    SET @sql = N'INSERT mig.Quelldatensatz (Quelltabelle, QuellId, Behandlung, Begruendung, Daten)
        SELECT @tab, ' + ISNULL(@pk, N'NULL') + N', @beh, @grund,
               (SELECT ' + @cols + N' FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
        FROM BauDorf.dbo.' + QUOTENAME(@tab) + N' s;';
    EXEC sp_executesql @sql, N'@tab sysname, @beh nvarchar(30), @grund nvarchar(400)', @tab, @beh, @grund;
    FETCH NEXT FROM c INTO @tab, @beh, @grund;
END
CLOSE c; DEALLOCATE c;

-- Termine: aktueller Teil übernommen, Termine des alten Objektmodells archiviert
INSERT mig.Quelldatensatz (Quelltabelle, QuellId, Behandlung, Begruendung, Daten)
SELECT N'ObjektTermine', CAST(s.ID AS nvarchar(50)),
       CASE WHEN x.Aktuell = 1 THEN N'übernommen' ELSE N'archiviert' END,
       CASE WHEN x.Aktuell = 1 THEN NULL ELSE N'Termin des alten Objektmodells (Testdaten)' END,
       (SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
FROM BauDorf.dbo.ObjektTermine s
CROSS APPLY (SELECT CASE WHEN s.Objekt2ID IS NOT NULL OR EXISTS (SELECT 1 FROM BauDorf.dbo.Kunden k WHERE k.KundeID = s.KundenID) THEN 1 ELSE 0 END Aktuell) x;

-- Sicherung und Importtabellen
INSERT mig.Quelldatensatz (Quelltabelle, QuellId, Behandlung, Begruendung, Daten)
SELECT N'Kunden_Backup', CAST(b.KundeID AS nvarchar(50)),
       CASE WHEN q.KundeID IS NULL THEN N'archiviert' ELSE N'übernommen' END,
       CASE WHEN q.KundeID IS NULL THEN N'Kontakt bereits vorhanden' ELSE N'Nur in der Sicherung vorhanden – als Kontakt übernommen' END,
       (SELECT b.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)
FROM BauDorf.dbo.Kunden_Backup b LEFT JOIN mig.KundenQuelle q ON q.KundeID = b.KundeID AND q.Herkunft = N'Kunden_Backup';
INSERT mig.Quelldatensatz (Quelltabelle, QuellId, Behandlung, Begruendung, Daten)
SELECT z.Tab, CAST(z.Nr AS nvarchar(50)), a.Behandlung, a.Begruendung, z.Daten
FROM mig.ImportZeile z JOIN mig.ImportAuswahl a ON a.Tab = z.Tab AND a.Nr = z.Nr;

-- Demo/Test
UPDATE mig.Quelldatensatz SET Behandlung = N'ausgeschlossen', Begruendung = N'Demo-/Testdaten (auf Wunsch nicht übernommen)'
WHERE (Quelltabelle = N'Objekt2' AND JSON_VALUE(Daten, '$.Projekt') = N'Müster Projekt')
   OR (Quelltabelle = N'Kunden' AND QuellId IN (N'6314', N'6315', N'6316', N'6414', N'6415', N'6416'))
   OR (Quelltabelle = N'Kunden_Backup' AND QuellId IN (N'4180', N'4181', N'4182'));

/* =====================================================================================
   B) Auswahllisten
   ===================================================================================== */
INSERT ref.Kontaktrolle (Name, Sortierung) SELECT Name, ISNULL(Sortierung, 0) FROM BauDorf.dbo.tblZielgruppe;

INSERT ref.Merkmal (Name, Gruppe, Sortierung)
SELECT Name, CASE WHEN Name IN (N'Core', N'Core-Plus', N'Value-Add', N'Opportunistisch', N'Forward') THEN N'Strategie' ELSE N'Assetklasse' END, MIN(Sortierung)
FROM (SELECT Name, ISNULL(Sortierung, 0) Sortierung FROM BauDorf.dbo.tblMerkmalKontakt
      UNION ALL SELECT Name, ISNULL(Sortierung, 0) FROM BauDorf.dbo.tblMerkmalObjekt) x
GROUP BY Name;
INSERT ref.Merkmal (Name, Gruppe, Sortierung)
SELECT v.Name, N'Ausstattung', 100 + v.Sort
FROM (VALUES (N'Aufzug',1),(N'Barrierefrei',2),(N'Keller',3),(N'Gäste-WC',4),(N'Einbauküche',5),(N'Balkon/Terrasse',6),(N'Loggia',7),
     (N'Garten',8),(N'Denkmalschutz',9),(N'Als Ferienwohnung nutzbar',10),(N'Abstellraum',11),(N'Kamin',12),(N'Pool',13),
     (N'Sauna',14),(N'Alarmanlage',15),(N'Wintergarten',16),(N'Klimaanlage',17)) v(Name, Sort)
WHERE v.Name NOT IN (SELECT Name FROM ref.Merkmal);

INSERT ref.Quelle (Name, Sortierung) SELECT Name, ISNULL(Sortierung, 0) FROM BauDorf.dbo.tblQuelle WHERE mig.fnLeer(Name) IS NOT NULL;
INSERT ref.Quelle (Name, Sortierung)
SELECT DISTINCT mig.fnLeer(Quelle), 900 FROM mig.KundenQuelle
WHERE mig.fnLeer(Quelle) IS NOT NULL AND mig.fnLeer(Quelle) <> N'Webseite' AND mig.fnLeer(Quelle) NOT IN (SELECT Name FROM ref.Quelle);

INSERT ref.Objektart (Name, Sortierung) SELECT Name, ISNULL(Sortierung, 0) FROM BauDorf.dbo.tblObjectart;
INSERT ref.Nutzungsart (Name, Sortierung) SELECT Name, ISNULL(Sortierung, 0) FROM BauDorf.dbo.tblNutzung WHERE Name NOT IN (N'Kauf', N'Miete');
INSERT ref.Objektstatus (Name, Sortierung) SELECT Name, ISNULL(Sortierung, 0) FROM BauDorf.dbo.ObjektStatus WHERE mig.fnLeer(Name) IS NOT NULL;
INSERT ref.Objektstatus (Name, Sortierung)
SELECT DISTINCT mig.fnLeer(Status), 10 FROM BauDorf.dbo.Objekt2
WHERE mig.fnLeer(Status) IS NOT NULL AND mig.fnLeer(Status) NOT IN (SELECT Name FROM ref.Objektstatus);
INSERT ref.Absagegrund (Name, Sortierung) SELECT Grund, ID FROM BauDorf.dbo.Deal_Absagegruende;
INSERT ref.Dealphase (Name, Sortierung, IstAbschluss, IstVerloren) VALUES
 (N'Neu',10,0,0),(N'Kontaktiert',20,0,0),(N'Exposé versendet',30,0,0),(N'Besichtigung',40,0,0),(N'Verhandlung',50,0,0),
 (N'Reserviert',60,0,0),(N'Notartermin',70,0,0),(N'Verkauft',80,1,0),(N'Verloren',90,0,1);

;WITH k AS (
    SELECT mig.fnLeer(Kategorie) k FROM BauDorf.dbo.Aufgaben
    UNION SELECT mig.fnLeer(Kategorie) FROM BauDorf.dbo.ObjektTermine
    UNION SELECT mig.fnLeer(Kategorie) FROM BauDorf.dbo.Objekt2Aktivitaet
    UNION SELECT N'Wiedervorlage')
INSERT ref.Aktivitaetskategorie (Name, Sortierung)
SELECT Name, MIN(Sortierung) FROM (
    SELECT CASE WHEN k LIKE N'[0-9][0-9][0-9] %' THEN LTRIM(SUBSTRING(k, 5, 100)) ELSE k END Name,
           ISNULL(TRY_CAST(CASE WHEN k LIKE N'[0-9][0-9][0-9] %' THEN LEFT(k, 3) END AS int), 999) Sortierung
    FROM k WHERE k IS NOT NULL) x
GROUP BY Name;

INSERT ref.Postleitzahl (Plz, Ort, Bundesland, Breite, Laenge)
SELECT RIGHT(N'00000' + LTRIM(RTRIM(PLZ)), 5), Ort, Bundesland, CAST(Latitude AS decimal(9,6)), CAST(Longitude AS decimal(9,6))
FROM BauDorf.dbo.PLZ_Liste2;
INSERT ref.Postleitzahl (Plz, Bundesland, Breite, Laenge)
SELECT p.Plz, MAX(CAST(l.Bundesland AS nvarchar(60))), MAX(CAST(l.Latitude AS decimal(9,6))), MAX(CAST(l.Longitude AS decimal(9,6)))
FROM BauDorf.dbo.PLZListe l CROSS APPLY (SELECT RIGHT(N'00000' + CAST(CAST(l.PLZ AS int) AS nvarchar(10)), 5) Plz) p
WHERE l.PLZ IS NOT NULL AND NOT EXISTS (SELECT 1 FROM ref.Postleitzahl z WHERE z.Plz = p.Plz)
GROUP BY p.Plz;
;WITH k AS (
    SELECT RIGHT(N'00000' + CAST(CAST(PLZ AS int) AS nvarchar(10)), 5) Plz, CAST(Kreis AS nvarchar(150)) Kreis, COUNT(*) n
    FROM BauDorf.dbo.PLZListe WHERE PLZ IS NOT NULL AND mig.fnLeer(CAST(Kreis AS nvarchar(150))) IS NOT NULL
    GROUP BY RIGHT(N'00000' + CAST(CAST(PLZ AS int) AS nvarchar(10)), 5), CAST(Kreis AS nvarchar(150))),
r AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY Plz ORDER BY n DESC, Kreis) rn FROM k)
UPDATE p SET Kreis = r.Kreis FROM ref.Postleitzahl p JOIN r ON r.Plz = p.Plz AND r.rn = 1;

/* =====================================================================================
   C) Kontakte
   ===================================================================================== */
-- C1: jede Quellzeile wird genau ein Kontakt (Person oder – ohne Personennamen – Unternehmen)
INSERT crm.Kontakt (Kontaktart, Firmenname, Anrede, Titel, Vorname, Nachname, Position, Geburtsdatum, QuelleId, Zustaendig,
                    Warnhinweis, LetzterKontaktAm, Werbeeinwilligung, Gesperrt, SpeichernBis, Archiviert, AltQuelle, AltId, AltNr, ErstelltAm)
SELECT CASE WHEN p.IstPerson = 1 THEN N'Person' ELSE N'Unternehmen' END,
       CASE WHEN p.IstPerson = 0 THEN COALESCE(mig.fnFirma(k.Firma), N'(ohne Namen)') END,
       mig.fnLeer(k.Anrede), mig.fnLeer(k.Titel),
       CASE WHEN p.IstPerson = 1 THEN LEFT(mig.fnLeer(k.Vorname), 150) END,
       CASE WHEN p.IstPerson = 1 THEN LEFT(mig.fnLeer(k.Nachname), 150) END,
       CASE WHEN mig.fnLeer(k.Position) = N'0' THEN NULL ELSE LEFT(mig.fnLeer(k.Position), 150) END,
       CAST(k.Geburtsdatum AS date), q.Id, mig.fnLeer(k.Betreuer),
       NULLIF(CONCAT_WS(CHAR(10), mig.fnLeer(k.Warnhinweis),
              CASE WHEN p.IstPerson = 0 AND mig.fnFirma(k.Firma) IS NULL THEN N'Name fehlt im Altsystem – bitte ergänzen.' END), N''),
       CAST(mig.fnDatum(k.Letztkontakt) AS date),
       CASE WHEN k.KontakterlaubnisErteilt = 1 OR k.NewsletterGewuenscht = 1 OR k.ImmobilienmailingGewuenscht = 1 THEN 1 ELSE 0 END,
       ISNULL(k.KontaktSperren, 0), CAST(k.SpeichernBisDatum AS date), ISNULL(k.Archiviert, 0),
       N'Kunden', k.KundeID, LEFT(mig.fnLeer(k.Nr), 20), k.ErstellDatum
FROM mig.KundenQuelle k
CROSS APPLY (SELECT CASE WHEN mig.fnLeer(k.Vorname) IS NULL AND mig.fnLeer(k.Nachname) IS NULL THEN 0 ELSE 1 END IstPerson) p
LEFT JOIN ref.Quelle q ON q.Name = CASE WHEN mig.fnLeer(k.Quelle) = N'Webseite' THEN N'Website' ELSE mig.fnLeer(k.Quelle) END;

-- C2: Unternehmen zu Personen (aus dem Firmennamen) — vorhandenes Unternehmen nutzen, sonst anlegen
INSERT crm.Kontakt (Kontaktart, Firmenname, AltQuelle, ErstelltAm)
SELECT N'Unternehmen', MIN(f.Firma), N'Firma (aus Kontakten)', MIN(k.ErstellDatum)
FROM mig.KundenQuelle k CROSS APPLY (SELECT mig.fnFirma(k.Firma) Firma) f
WHERE (mig.fnLeer(k.Vorname) IS NOT NULL OR mig.fnLeer(k.Nachname) IS NOT NULL) AND f.Firma IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM crm.Kontakt u WHERE u.Kontaktart = N'Unternehmen' AND u.Firmenname = f.Firma)
GROUP BY f.Firma;

DROP TABLE IF EXISTS #k;
CREATE TABLE #k (KundeID int PRIMARY KEY, KontaktId int NOT NULL, IstPerson bit NOT NULL, FirmaId int NULL, Ziel int NULL, Herkunft nvarchar(30) COLLATE DATABASE_DEFAULT);
INSERT #k (KundeID, KontaktId, IstPerson, Herkunft)
SELECT k.KundeID, c.Id, CASE WHEN c.Kontaktart = N'Person' THEN 1 ELSE 0 END, k.Herkunft
FROM mig.KundenQuelle k JOIN crm.Kontakt c ON c.AltQuelle = N'Kunden' AND c.AltId = k.KundeID;
UPDATE x SET FirmaId = (SELECT MIN(u.Id) FROM crm.Kontakt u WHERE u.Kontaktart = N'Unternehmen' AND u.Firmenname = mig.fnFirma(k.Firma))
FROM #k x JOIN mig.KundenQuelle k ON k.KundeID = x.KundeID
WHERE x.IstPerson = 1 AND mig.fnFirma(k.Firma) IS NOT NULL;
UPDATE c SET FirmaId = x.FirmaId FROM crm.Kontakt c JOIN #k x ON x.KontaktId = c.Id WHERE x.FirmaId IS NOT NULL;
UPDATE #k SET Ziel = COALESCE(FirmaId, KontaktId);   -- Ziel für firmenbezogene Angaben (Webseite, Adresse, Rollen, Merkmale)

UPDATE c SET Warnhinweis = CONCAT_WS(CHAR(10), c.Warnhinweis, N'Unternehmen mehrfach vorhanden – Dublette prüfen.')
FROM crm.Kontakt c
WHERE c.Kontaktart = N'Unternehmen' AND c.Firmenname <> N'(ohne Namen)'
  AND (SELECT COUNT(*) FROM crm.Kontakt d WHERE d.Kontaktart = N'Unternehmen' AND d.Firmenname = c.Firmenname) > 1;

INSERT mig.IdZuordnung (Quelltabelle, QuellId, Zieltabelle, ZielId)
SELECT N'Kunden', KundeID, N'crm.Kontakt', KontaktId FROM #k;

-- C3: Kommunikation — Telefon/E-Mail an der Person, Webseite am Unternehmen
INSERT crm.Kommunikation (KontaktId, Kanal, Wert, Bezeichnung)
SELECT x.KontaktId, v.Kanal, LEFT(v.Wert, 400), v.Bez
FROM #k x JOIN mig.KundenQuelle k ON k.KundeID = x.KundeID
CROSS APPLY (VALUES (N'Telefon', mig.fnLeer(k.Telefon), CAST(NULL AS nvarchar(80))), (N'Mobil', mig.fnLeer(k.Mobil), NULL),
                    (N'Telefon', mig.fnLeer(k.BueroTelefon), N'Büro'), (N'Mobil', mig.fnLeer(k.BueroMobil), N'Büro')) v(Kanal, Wert, Bez)
WHERE v.Wert IS NOT NULL;
INSERT crm.Kommunikation (KontaktId, Kanal, Wert)
SELECT x.KontaktId, N'E-Mail', e.Email
FROM #k x JOIN mig.KundenQuelle k ON k.KundeID = x.KundeID CROSS APPLY mig.fnEmails(k.Email) e;
INSERT crm.Kommunikation (KontaktId, Kanal, Wert)
SELECT DISTINCT x.Ziel, N'Webseite', LEFT(v.Wert, 400)
FROM #k x JOIN mig.KundenQuelle k ON k.KundeID = x.KundeID
CROSS APPLY (VALUES (mig.fnLeer(k.Homepage)), (mig.fnLeer(k.Webseite2))) v(Wert)
WHERE v.Wert IS NOT NULL;

-- C4: Adressen am Unternehmen (bei Privatpersonen an der Person), ohne Doppelungen
INSERT crm.Adresse (KontaktId, Adressart, Strasse, Plz, Ort, Land)
SELECT DISTINCT x.Ziel, CASE WHEN x.FirmaId IS NULL AND k.Privatkunde = 1 THEN N'Privat' ELSE N'Geschäftlich' END,
       LEFT(COALESCE(mig.fnLeer(k.Str), mig.fnLeer(k.Adresse)), 300), LEFT(mig.fnLeer(k.PLZ), 10), LEFT(mig.fnLeer(k.Ort), 150), LEFT(mig.fnLeer(k.Land), 80)
FROM #k x JOIN mig.KundenQuelle k ON k.KundeID = x.KundeID
WHERE COALESCE(mig.fnLeer(k.Str), mig.fnLeer(k.Adresse), mig.fnLeer(k.PLZ), mig.fnLeer(k.Ort), mig.fnLeer(k.Land)) IS NOT NULL;
INSERT crm.Adresse (KontaktId, Adressart, Strasse)
SELECT DISTINCT x.Ziel, N'Weitere', LEFT(mig.fnLeer(k.Adresse), 300)
FROM #k x JOIN mig.KundenQuelle k ON k.KundeID = x.KundeID
WHERE mig.fnLeer(k.Str) IS NOT NULL AND mig.fnLeer(k.Adresse) IS NOT NULL AND mig.fnLeer(k.Str) <> mig.fnLeer(k.Adresse);

-- C5: Ansprechpartner 1–3 → eigene Personen beim Unternehmen
-- Steht im Namensfeld nur eine Anrede/ein Titel ("Frau", "Dr.", "Frau Dr."), ist das KEIN Name:
-- dann keine eigene Person, die Anrede wandert in die Bezeichnung von Telefon/E-Mail.
DECLARE @ap TABLE (KundeID int, Nr int, Name nvarchar(400), Anrede nvarchar(400), Telefon nvarchar(400), Email nvarchar(max));
INSERT @ap
SELECT k.KundeID, v.Nr,
       CASE WHEN s.NurAnrede = 1 OR TRY_CAST(REPLACE(v.Name, N',', N'.') AS float) IS NOT NULL THEN NULL ELSE mig.fnLeer(v.Name) END,  -- "0" ist kein Name
       CASE WHEN s.NurAnrede = 1 THEN mig.fnLeer(v.Name) END,
       mig.fnLeer(v.Tel), mig.fnLeer(v.Mail)
FROM mig.KundenQuelle k
CROSS APPLY (VALUES (1, k.Ansprechpartner1Name, k.Ansprechpartner1Telefon, k.Ansprechpartner1Email),
                    (2, k.Ansprechpartner2Name, k.Ansprechpartner2Telefon, k.Ansprechpartner2Email),
                    (3, k.Ansprechpartner3Name, k.Ansprechpartner3Telefon, k.Ansprechpartner3Email)) v(Nr, Name, Tel, Mail)
CROSS APPLY (SELECT CASE WHEN mig.fnLeer(v.Name) IS NOT NULL AND mig.fnLeer(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                  N' ' + v.Name + N' ', N' Herrn ', N' '), N' Herr ', N' '), N' Frau ', N' '), N' Hr. ', N' '), N' Fr. ', N' '), N' Prof. ', N' '), N' Dr. ', N' '), N'.', N'')) IS NULL
                  THEN 1 ELSE 0 END NurAnrede) s
WHERE COALESCE(mig.fnLeer(v.Name), mig.fnLeer(v.Tel), mig.fnLeer(v.Mail)) IS NOT NULL;

INSERT crm.Kontakt (Kontaktart, FirmaId, Anrede, Titel, Vorname, Nachname, AltQuelle, AltId, ErstelltAm)
SELECT N'Person', CASE WHEN x.IstPerson = 0 THEN x.KontaktId ELSE x.FirmaId END, n.Anrede, n.Titel, n.Vorname, n.Nachname,
       N'Kunden.Ansprechpartner' + CAST(a.Nr AS nvarchar(1)), a.KundeID, k.ErstellDatum
FROM @ap a JOIN #k x ON x.KundeID = a.KundeID JOIN mig.KundenQuelle k ON k.KundeID = a.KundeID
CROSS APPLY mig.fnNameZerlegen(a.Name) n
WHERE a.Name IS NOT NULL;

INSERT crm.Kommunikation (KontaktId, Kanal, Wert)
SELECT c.Id, N'Telefon', LEFT(a.Telefon, 400)
FROM @ap a JOIN crm.Kontakt c ON c.AltQuelle = N'Kunden.Ansprechpartner' + CAST(a.Nr AS nvarchar(1)) AND c.AltId = a.KundeID
WHERE a.Telefon IS NOT NULL;
INSERT crm.Kommunikation (KontaktId, Kanal, Wert)
SELECT c.Id, N'E-Mail', e.Email
FROM @ap a JOIN crm.Kontakt c ON c.AltQuelle = N'Kunden.Ansprechpartner' + CAST(a.Nr AS nvarchar(1)) AND c.AltId = a.KundeID
CROSS APPLY mig.fnEmails(a.Email) e;
-- Hauptkontakt ist Person ohne Firma → Beziehung statt Firmenzugehörigkeit
INSERT crm.KontaktBeziehung (KontaktId, ZielKontaktId, Beziehungsart)
SELECT x.KontaktId, c.Id, N'Ansprechpartner'
FROM @ap a JOIN #k x ON x.KundeID = a.KundeID
JOIN crm.Kontakt c ON c.AltQuelle = N'Kunden.Ansprechpartner' + CAST(a.Nr AS nvarchar(1)) AND c.AltId = a.KundeID
WHERE a.Name IS NOT NULL AND x.IstPerson = 1 AND x.FirmaId IS NULL;
-- ohne Namen: Telefon/E-Mail am Unternehmen bzw. Hauptkontakt, gekennzeichnet
INSERT crm.Kommunikation (KontaktId, Kanal, Wert, Bezeichnung)
SELECT x.Ziel, N'Telefon', LEFT(a.Telefon, 400), N'Ansprechpartner ' + CAST(a.Nr AS nvarchar(1)) + ISNULL(N' (' + a.Anrede + N')', N'')
FROM @ap a JOIN #k x ON x.KundeID = a.KundeID WHERE a.Name IS NULL AND a.Telefon IS NOT NULL;
INSERT crm.Kommunikation (KontaktId, Kanal, Wert, Bezeichnung)
SELECT x.Ziel, N'E-Mail', e.Email, N'Ansprechpartner ' + CAST(a.Nr AS nvarchar(1)) + ISNULL(N' (' + a.Anrede + N')', N'')
FROM @ap a JOIN #k x ON x.KundeID = a.KundeID CROSS APPLY mig.fnEmails(a.Email) e WHERE a.Name IS NULL;

-- C6: Rollen (Investorentyp) am Unternehmen; "Privatkunde" an der Person
DECLARE @rolle TABLE (KundeID int, Rolle nvarchar(80), Zusatz nvarchar(120));
INSERT @rolle
SELECT k.KundeID,
       CASE WHEN CHARINDEX(N':', t.t) > 0 THEN mig.fnLeer(LEFT(t.t, CHARINDEX(N':', t.t) - 1)) ELSE t.t END,
       CASE WHEN CHARINDEX(N':', t.t) > 0 THEN mig.fnLeer(SUBSTRING(t.t, CHARINDEX(N':', t.t) + 1, 200)) END
FROM mig.KundenQuelle k
CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(CONCAT(k.KontaktStatus, N',', k.KundenTyp), N',')) t
WHERE t.t IS NOT NULL;
INSERT @rolle
SELECT k.KundeID, v.Rolle, NULL
FROM mig.KundenQuelle k
CROSS APPLY (VALUES
    (N'Bestandshalter',            CASE WHEN LOWER(mig.fnLeer(k.Bestandsartikel)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Projektentwickler',         CASE WHEN LOWER(mig.fnLeer(k.Projektentwickler)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Bauträger',                 CASE WHEN LOWER(mig.fnLeer(k.Bautraeger)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Family Office',             CASE WHEN LOWER(mig.fnLeer(k.FamD)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Fondsgesellschaft',         CASE WHEN LOWER(mig.fnLeer(k.Fonds)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Pensionskasse',             CASE WHEN LOWER(mig.fnLeer(k.PK)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Versicherungsgesellschaft', CASE WHEN LOWER(mig.fnLeer(k.VersK)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Aufteiler',                 CASE WHEN LOWER(mig.fnLeer(k.Aufteiler)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Wiederverkäufer',           CASE WHEN LOWER(mig.fnLeer(k.VerkauferIhrebOjekteWiederVerkauftOderNicht)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Firmenkunde',               CASE WHEN mig.fnLeer(k.VerkauferIhrebOjekteWiederVerkauftOderNicht) = N'Firmenkunde' THEN 1 ELSE 0 END),
    (N'Optimierer',                CASE WHEN k.Optimierer = 1 THEN 1 ELSE 0 END),
    (N'Sanierer',                  CASE WHEN k.Sanierer = 1 THEN 1 ELSE 0 END),
    (N'Privatkunde',               CASE WHEN k.Privatkunde = 1 THEN 1 ELSE 0 END),
    (N'Käufer',                    CASE WHEN k.IstEinkaeufer = 1 THEN 1 ELSE 0 END),
    (N'Verkäufer',                 CASE WHEN k.IstVerkaeufer = 1 THEN 1 ELSE 0 END)
) v(Rolle, Aktiv)
WHERE v.Aktiv = 1;
INSERT @rolle
SELECT k.KundeID, t.t, NULL
FROM mig.KundenQuelle k CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(k.Merkmale, N',')) t
WHERE t.t IN (SELECT Name FROM ref.Kontaktrolle);
UPDATE @rolle SET Rolle = N'Bestandshalter' WHERE Rolle = N'Bestandhalter';   -- Tippfehler im Altsystem

INSERT ref.Kontaktrolle (Name, Sortierung) SELECT DISTINCT Rolle, 900 FROM @rolle WHERE Rolle NOT IN (SELECT Name FROM ref.Kontaktrolle);
INSERT crm.KontaktRolle (KontaktId, KontaktrolleId, Zusatz)
SELECT z.KontaktId, r.Id, STRING_AGG(z.Zusatz, N', ')
FROM (SELECT DISTINCT CASE WHEN x.Rolle = N'Privatkunde' THEN k.KontaktId ELSE k.Ziel END KontaktId, x.Rolle, x.Zusatz
      FROM @rolle x JOIN #k k ON k.KundeID = x.KundeID) z
JOIN ref.Kontaktrolle r ON r.Name = z.Rolle
GROUP BY z.KontaktId, r.Id;

-- C7: Merkmale (Ankaufsinteresse) am Unternehmen
DECLARE @merk TABLE (KundeID int, Merkmal nvarchar(80));
INSERT @merk
SELECT k.KundeID, v.Merkmal
FROM mig.KundenQuelle k
CROSS APPLY (VALUES
    (N'Pflegeheim', k.Pflege), (N'Mikroapartments', k.Mikro), (N'Öffentlich gefördert', k.Oeffentliche),
    (N'Gewerbe', k.Gewerbe), (N'Einzelhandel', k.Einzelhandel), (N'Bürogebäude', k.Buero), (N'Hotel', k.Hotels),
    (N'Ärztehaus', k.Aerztehaus), (N'Denkmal', k.Denkmal), (N'Kindertagesstätte', k.Kita), (N'Parkhaus', k.Parken),
    (N'Logistikhalle', k.Logistik), (N'Halle', k.Hallen), (N'Grundstück', k.Grundstueck), (N'Core', k.Core),
    (N'Forward', k.Forward), (N'Einkaufszentrum', k.EKZ), (N'Einkaufszentrum', k.Einkaufszentrum), (N'Portfolio', k.Portfolio),
    (N'Eigentumswohnung', k.Eigentumswohnung), (N'Einfamilienhaus', k.Einfamilienhaus), (N'Mehrfamilienhaus', k.Mehrfamilienhaus),
    (N'Wohnanlage', k.Wohnanlage), (N'Wohn- und Geschäftshaus', k.WohnundGeschaftshaus), (N'Stationäre Pflege', k.StationarePflege),
    (N'Betreutes Wohnen', k.BetreutesWohnen), (N'Öffentliche Gebäude', k.OeffentlicheGebaude),
    -- Spaltennamen des Altsystems laut Original-Excel (Tabelle1): GRWo = "GrundstückWohnen", GRNeu = "GrundstückGewerbe"
    (N'Wohnimmobilien',     CASE WHEN LOWER(mig.fnLeer(k.Wohnen)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Grundstück Gewerbe', CASE WHEN LOWER(mig.fnLeer(k.GRNeu)) IN (N'1', N'x') THEN 1 ELSE 0 END),
    (N'Grundstück Wohnen', CASE WHEN LOWER(mig.fnLeer(k.GRWo)) IN (N'1', N'x') THEN 1 ELSE 0 END)
) v(Merkmal, Aktiv)
WHERE v.Aktiv = 1;
INSERT @merk SELECT l.KundeID, m.Name FROM BauDorf.dbo.KundeMerkmalLink l JOIN BauDorf.dbo.tblMerkmalKontakt m ON m.MerkmalID = l.MerkmalID;
INSERT @merk
SELECT k.KundeID, t.t FROM mig.KundenQuelle k CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(k.Merkmale, N',')) t
WHERE t.t IS NOT NULL AND t.t NOT IN (SELECT Name FROM ref.Kontaktrolle);

INSERT ref.Merkmal (Name, Gruppe, Sortierung) SELECT DISTINCT Merkmal, N'Assetklasse', 900 FROM @merk WHERE Merkmal NOT IN (SELECT Name FROM ref.Merkmal);
INSERT crm.KontaktMerkmal (KontaktId, MerkmalId)
SELECT DISTINCT k.Ziel, m.Id FROM @merk x JOIN #k k ON k.KundeID = x.KundeID JOIN ref.Merkmal m ON m.Name = x.Merkmal;

-- C7b: Kriterien, die beim Einlesen ins Altsystem verloren gingen, aus den Importlisten ergänzen.
-- Betrifft "Grundstück Wohnen" (in Kunden durchgehend leer), "Pensionskasse" (Kunden.PK leer) und "Wiederverkäufer".
-- Nur für Importzeilen, die einem vorhandenen Kontakt zugeordnet wurden (per E-Mail oder Vor-/Nachname).
DECLARE @nach TABLE (KundeID int, Art nchar(1), Name nvarchar(80));
;WITH z AS (
    SELECT z.Tab, z.Nr, z.Daten, a.Vorname, a.Nachname
    FROM mig.ImportZeile z JOIN mig.ImportAuswahl a ON a.Tab = z.Tab AND a.Nr = z.Nr
    WHERE a.Behandlung = N'archiviert' AND a.Begruendung = N'Kontakt bereits vorhanden'),
f AS (
    SELECT z.Tab, z.Nr, m.Art, m.Name
    FROM z CROSS APPLY OPENJSON(z.Daten) j
    JOIN (VALUES (N'GRWo', N'M', N'Grundstück Wohnen'), (N'GrundstückWohnen', N'M', N'Grundstück Wohnen'),
                 (N'PK', N'R', N'Pensionskasse'), (N'Pensionskasse', N'R', N'Pensionskasse'),
                 (N'Wiederverkäufer', N'R', N'Wiederverkäufer'), (N'VerkauferIhrebOjekteWiederVerkauftOderNicht', N'R', N'Wiederverkäufer')
         ) m(Spalte, Art, Name) ON m.Spalte = RTRIM(j.[key]) COLLATE DATABASE_DEFAULT
    WHERE LOWER(mig.fnLeer(j.value)) IN (N'1', N'x', N'true')),
treffer AS (
    -- per E-Mail (aus jedem Feld der Zeile, wegen verrutschter Spalten)
    SELECT DISTINCT z.Tab, z.Nr, k.KundeID
    FROM z CROSS APPLY OPENJSON(z.Daten) j CROSS APPLY mig.fnEmails(j.value) e
    JOIN mig.KundenQuelle k ON k.Herkunft IN (N'Kunden', N'Kunden_Backup')
    CROSS APPLY (VALUES (k.Email), (k.Ansprechpartner1Email), (k.Ansprechpartner2Email), (k.Ansprechpartner3Email)) v(x)
    CROSS APPLY mig.fnEmails(v.x) ke
    WHERE j.type = 1 AND j.value LIKE N'%@%' AND e.Email LIKE N'%@%' AND LOWER(ke.Email) = LOWER(e.Email) COLLATE DATABASE_DEFAULT
    UNION
    -- per Name
    SELECT z.Tab, z.Nr, k.KundeID
    FROM z JOIN mig.KundenQuelle k ON k.Herkunft IN (N'Kunden', N'Kunden_Backup')
     AND mig.fnLeer(k.Nachname) = z.Nachname AND ISNULL(mig.fnLeer(k.Vorname), N'') = ISNULL(z.Vorname, N'')
    WHERE z.Nachname IS NOT NULL)
INSERT @nach SELECT DISTINCT t.KundeID, f.Art, f.Name FROM f JOIN treffer t ON t.Tab = f.Tab AND t.Nr = f.Nr;

INSERT ref.Merkmal (Name, Gruppe, Sortierung) SELECT DISTINCT Name, N'Assetklasse', 900 FROM @nach WHERE Art = N'M' AND Name NOT IN (SELECT Name FROM ref.Merkmal);
INSERT ref.Kontaktrolle (Name, Sortierung) SELECT DISTINCT Name, 900 FROM @nach WHERE Art = N'R' AND Name NOT IN (SELECT Name FROM ref.Kontaktrolle);
INSERT crm.KontaktMerkmal (KontaktId, MerkmalId)
SELECT DISTINCT k.Ziel, m.Id FROM @nach x JOIN #k k ON k.KundeID = x.KundeID JOIN ref.Merkmal m ON m.Name = x.Name
WHERE x.Art = N'M' AND NOT EXISTS (SELECT 1 FROM crm.KontaktMerkmal e WHERE e.KontaktId = k.Ziel AND e.MerkmalId = m.Id);
PRINT CONCAT(N'Aus Importlisten ergänzte Merkmale: ', @@ROWCOUNT);
INSERT crm.KontaktRolle (KontaktId, KontaktrolleId, Zusatz)
SELECT DISTINCT k.Ziel, r.Id, N'aus Importliste ergänzt' FROM @nach x JOIN #k k ON k.KundeID = x.KundeID JOIN ref.Kontaktrolle r ON r.Name = x.Name
WHERE x.Art = N'R' AND NOT EXISTS (SELECT 1 FROM crm.KontaktRolle e WHERE e.KontaktId = k.Ziel AND e.KontaktrolleId = r.Id);
PRINT CONCAT(N'Aus Importlisten ergänzte Rollen: ', @@ROWCOUNT);

-- C8: verknüpfte Kontakte
INSERT crm.KontaktBeziehung (KontaktId, ZielKontaktId, Beziehungsart)
SELECT DISTINCT a.KontaktId, b.KontaktId, N'Verknüpft'
FROM BauDorf.dbo.KundeKontaktLink l JOIN #k a ON a.KundeID = l.KundeID JOIN #k b ON b.KundeID = l.KundeID2
WHERE a.KontaktId <> b.KontaktId;

/* =====================================================================================
   D) Suchprofile
   ===================================================================================== */
INSERT crm.Suchprofil (KontaktId, Bezeichnung, Aktiv, Vermarktungsart, Orte, Regionen, RadiusKm, RadiusOrt,
                       KaufpreisVon, KaufpreisBis, FlaecheVon, FlaecheBis, FaktorVon, FaktorBis, Notiz, AltQuelle, AltId)
SELECT x.KontaktId, mig.fnLeer(s.Bezeichnung), ISNULL(s.Aktiv, 1),
       CASE mig.fnLeer(s.KaufMiete) WHEN N'Kaufen' THEN N'Kauf' WHEN N'Kauf' THEN N'Kauf' WHEN N'Mieten' THEN N'Miete' WHEN N'Miete' THEN N'Miete' END,
       mig.fnLeer(s.Staedte), mig.fnLeer(s.Regionen), s.RadiusKm, mig.fnLeer(s.RadiusOrt),
       s.KaufpreisVon, s.KaufpreisBis, s.FlaecheVon, s.FlaecheBis, s.FaktorVon, s.FaktorBis, mig.fnLeer(s.Notiz),
       N'KundeSuchprofil', s.SuchprofilID
FROM BauDorf.dbo.KundeSuchprofil s JOIN #k x ON x.KundeID = s.KundeID;

-- weitere Kriterien des Altsystems als Text an die Notiz
;WITH j AS (
    SELECT s.SuchprofilID, x.[key] COLLATE DATABASE_DEFAULT Spalte, x.value Wert, col.column_id
    FROM BauDorf.dbo.KundeSuchprofil s
    CROSS APPLY OPENJSON((SELECT s.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)) x
    JOIN BauDorf.sys.columns col ON col.object_id = OBJECT_ID(N'BauDorf.dbo.KundeSuchprofil') AND col.name COLLATE DATABASE_DEFAULT = x.[key] COLLATE DATABASE_DEFAULT
    WHERE mig.fnJsonLeer(x.value, x.type) = 0),
r AS (
    SELECT SuchprofilID, STRING_AGG(CAST(Spalte + N': ' + Wert AS nvarchar(max)), CHAR(10)) WITHIN GROUP (ORDER BY column_id) Txt
    FROM j
    WHERE Spalte NOT IN (N'SuchprofilID', N'KundeID', N'Bezeichnung', N'Aktiv', N'KaufMiete', N'Staedte', N'Regionen', N'RadiusKm',
                         N'RadiusOrt', N'KaufpreisVon', N'KaufpreisBis', N'FlaecheVon', N'FlaecheBis', N'FaktorVon', N'FaktorBis',
                         N'Notiz', N'Merkmale', N'Objektart')
    GROUP BY SuchprofilID)
UPDATE p SET Notiz = CONCAT_WS(CHAR(10), p.Notiz, N'Weitere Kriterien (Altsystem):', r.Txt)
FROM crm.Suchprofil p JOIN r ON p.AltQuelle = N'KundeSuchprofil' AND p.AltId = r.SuchprofilID;

INSERT ref.Merkmal (Name, Gruppe, Sortierung)
SELECT DISTINCT t.t, N'Assetklasse', 900 FROM BauDorf.dbo.KundeSuchprofil s CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(s.Merkmale, N',')) t
WHERE t.t IS NOT NULL AND t.t NOT IN (SELECT Name FROM ref.Merkmal);
INSERT crm.SuchprofilMerkmal (SuchprofilId, MerkmalId)
SELECT DISTINCT p.Id, m.Id
FROM BauDorf.dbo.KundeSuchprofil s JOIN crm.Suchprofil p ON p.AltQuelle = N'KundeSuchprofil' AND p.AltId = s.SuchprofilID
CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(s.Merkmale, N',')) t JOIN ref.Merkmal m ON m.Name = t.t;
INSERT ref.Objektart (Name, Sortierung)
SELECT DISTINCT t.t, 900 FROM BauDorf.dbo.KundeSuchprofil s CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(s.Objektart, N',')) t
WHERE t.t IS NOT NULL AND t.t NOT IN (SELECT Name FROM ref.Objektart);
INSERT crm.SuchprofilObjektart (SuchprofilId, ObjektartId)
SELECT DISTINCT p.Id, o.Id
FROM BauDorf.dbo.KundeSuchprofil s JOIN crm.Suchprofil p ON p.AltQuelle = N'KundeSuchprofil' AND p.AltId = s.SuchprofilID
CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(s.Objektart, N',')) t JOIN ref.Objektart o ON o.Name = t.t;

-- Ankaufskriterien aus den Kontaktstammdaten → ein Suchprofil je Unternehmen (bzw. Person), identische Kriterien nur einmal
INSERT crm.Suchprofil (KontaktId, Bezeichnung, Aktiv, Orte, RadiusKm, KaufpreisVon, KaufpreisBis, FaktorBis, AltQuelle, AltId)
SELECT x.Ziel, N'Ankaufsprofil (Altsystem)', 1, v.Orte, v.RadiusKm, v.Von, v.Bis, v.Faktor, N'Kunden', MIN(k.KundeID)
FROM mig.KundenQuelle k JOIN #k x ON x.KundeID = k.KundeID
CROSS APPLY (SELECT mig.fnLeer(k.Lage) Orte,
                    CASE WHEN k.Umkreis > 0 THEN k.Umkreis END RadiusKm,
                    CASE WHEN k.MinWert > 0 THEN CAST(k.MinWert AS decimal(18,2)) END Von,
                    CASE WHEN k.MaxWert > 0 THEN CAST(k.MaxWert AS decimal(18,2)) END Bis,
                    CASE WHEN TRY_CAST(mig.fnLeer(k.Faktor) AS decimal(9,2)) > 0 THEN TRY_CAST(mig.fnLeer(k.Faktor) AS decimal(9,2)) END Faktor) v
WHERE COALESCE(CAST(v.Orte AS nvarchar(max)), CAST(v.RadiusKm AS nvarchar(20)), CAST(v.Von AS nvarchar(30)), CAST(v.Bis AS nvarchar(30)), CAST(v.Faktor AS nvarchar(20))) IS NOT NULL
GROUP BY x.Ziel, v.Orte, v.RadiusKm, v.Von, v.Bis, v.Faktor;

/* =====================================================================================
   E) Objekte (ohne Demo "Müster Projekt")
   ===================================================================================== */
INSERT ref.Objektart (Name, Sortierung)
SELECT DISTINCT mig.fnLeer(Objektart), 900 FROM BauDorf.dbo.Objekt2
WHERE mig.fnLeer(Objektart) IS NOT NULL AND mig.fnLeer(Objektart) NOT IN (SELECT Name FROM ref.Objektart);
INSERT ref.Nutzungsart (Name, Sortierung)
SELECT DISTINCT mig.fnLeer(Nutzungsart), 900 FROM BauDorf.dbo.Objekt2
WHERE mig.fnLeer(Nutzungsart) IS NOT NULL AND mig.fnLeer(Nutzungsart) NOT IN (N'Kauf', N'Miete')
  AND mig.fnLeer(Nutzungsart) NOT IN (SELECT Name FROM ref.Nutzungsart);

INSERT crm.Objekt (Objektnummer, Bezeichnung, Titel, ObjektartId, NutzungsartId, ObjektstatusId, Vermarktungsart,
    Strasse, Hausnummer, Plz, Ort, Land, Breite, Laenge,
    Baujahr, ModernisiertJahr, SaniertJahr, Objektzustand, Ausstattungsqualitaet, Zimmer, Etage, Wohnflaeche, Nutzflaeche, Grundstuecksflaeche,
    Stellplatz, VerfuegbarAb, Grundstueckstyp, Erschliessung, Bebaubarkeit,
    Kaufpreis, PreisAufAnfrage, PreisProQm, JnkmIst, JnkmSoll, WertVon, WertBis, RealisierterPreis, VerkauftAm,
    Auftragsart, AuftragVon, AuftragBis, AuftragLaufzeit, Provision, Provisionshinweis,
    Objektbeschreibung, Lagebeschreibung, Ausstattungsbeschreibung, InterneNotiz, Zustaendig, AltId, ErstelltAm)
SELECT mig.fnLeer(o.Einheitennummer), mig.fnLeer(o.Projekt), mig.fnLeer(o.Ueberschrift), oa.Id, nu.Id, os.Id,
    CASE WHEN COALESCE(mig.fnLeer(o.Kategorie), mig.fnLeer(o.Nutzungsart)) IN (N'Kauf', N'Kaufen') THEN N'Kauf'
         WHEN COALESCE(mig.fnLeer(o.Kategorie), mig.fnLeer(o.Nutzungsart)) IN (N'Miete', N'Mieten') THEN N'Miete' END,
    mig.fnLeer(o.Strasse), mig.fnLeer(o.Hausnummer), mig.fnLeer(o.PLZ), mig.fnLeer(o.Ort), mig.fnLeer(o.Land),
    TRY_CAST(REPLACE(CAST(o.KoordinateLat AS nvarchar(50)), N',', N'.') AS decimal(9,6)),
    TRY_CAST(REPLACE(CAST(o.KoordinateLng AS nvarchar(50)), N',', N'.') AS decimal(9,6)),
    TRY_CAST(o.Baujahr AS smallint), TRY_CAST(o.Letzte_Modernisierung AS smallint), TRY_CAST(o.Letzte_Sanierung AS smallint),
    mig.fnLeer(o.Objektzustand), mig.fnLeer(o.QualitaetAusstattung), TRY_CAST(o.Zimmer AS decimal(6,1)), mig.fnLeer(o.Etage),
    o.Wohnflaeche, o.Nutzflaeche, o.Grundstuecksflaeche,
    NULLIF(CONCAT_WS(N', ', mig.fnLeer(o.Stellplatztyp),
                     CASE WHEN o.AnzahlParkplaetze > 0 THEN CONCAT(o.AnzahlParkplaetze, N' Stellplätze') END,
                     CASE WHEN o.StellplatzPreis > 0 THEN CONCAT(N'je ', o.StellplatzPreis, N' €') END), N''),
    mig.fnLeer(o.VerfuegbarAb), mig.fnLeer(o.Grundstueckstyp), mig.fnLeer(o.Erschliessung), mig.fnLeer(o.BebaubarNach),
    o.Kaufpreis, ISNULL(o.PreisAufAnfrage, 0), o.PreisProQm, COALESCE(o.JNKM_IST, o.JNKM), o.JNKM_SOLL,
    o.BewertungVon, o.BewertungBis, o.RealisierterPreis, o.Vermittlungsdatum,
    mig.fnLeer(o.Auftragsart), o.AuftragVon, o.AuftragBis, mig.fnLeer(o.Laufzeit),
    NULLIF(CONCAT_WS(N'; ',
        CASE WHEN o.AussenprovisionWert IS NOT NULL THEN CONCAT(N'Käufer: ', FORMAT(o.AussenprovisionWert, N'0.##', N'de-DE'), N' ', mig.fnLeer(o.AussenprovisionExposeEinheit)) END,
        CASE WHEN mig.fnLeer(o.AussenprovisionExpose) IS NOT NULL THEN N'Käufer (Exposé): ' + mig.fnLeer(o.AussenprovisionExpose) END,
        CASE WHEN o.InnenprovisionWert IS NOT NULL THEN CONCAT(N'Verkäufer: ', FORMAT(o.InnenprovisionWert, N'0.##', N'de-DE')) END,
        CASE WHEN mig.fnLeer(o.InnenprovisionText) IS NOT NULL THEN N'Verkäufer: ' + mig.fnLeer(o.InnenprovisionText) END,
        CASE WHEN o.Gesamtprovision IS NOT NULL THEN CONCAT(N'Gesamt: ', o.Gesamtprovision) END), N''),
    mig.fnLeer(o.Provisionshinweis),
    mig.fnLeer(o.Objektbeschreibung), mig.fnLeer(o.Lage), mig.fnLeer(o.AusstattungText), mig.fnLeer(o.InterneNotiz),
    mig.fnLeer(o.Betreuer), o.Objekt2ID, o.ErstelltAm
FROM BauDorf.dbo.Objekt2 o
LEFT JOIN ref.Objektart oa ON oa.Name = mig.fnLeer(o.Objektart)
LEFT JOIN ref.Objektstatus os ON os.Name = mig.fnLeer(o.Status)
LEFT JOIN ref.Nutzungsart nu ON nu.Name = mig.fnLeer(o.Nutzungsart)
WHERE ISNULL(mig.fnLeer(o.Projekt), N'') <> N'Müster Projekt';

INSERT mig.IdZuordnung (Quelltabelle, QuellId, Zieltabelle, ZielId)
SELECT N'Objekt2', AltId, N'crm.Objekt', Id FROM crm.Objekt;

INSERT crm.Energieausweis (ObjektId, Status, Ausweisart, Effizienzklasse, Energiekennwert, Energietraeger, Heizungsart, BaujahrAnlage,
                           AusgestelltAm, GueltigBis, InklWarmwasser)
SELECT ob.Id, mig.fnLeer(o.Energieausweis), mig.fnLeer(o.Energieausweistyp), mig.fnLeer(o.Energieeffizienzklasse),
       LEFT(mig.fnLeer(CAST(o.Energieverbrauchswert AS nvarchar(100))), 60), mig.fnLeer(o.WesentlicherEnergietraeger), mig.fnLeer(o.Heizungsart),
       LEFT(mig.fnLeer(CAST(o.BaujahrAnlagentechnik AS nvarchar(40))), 20), o.EAAusstellungsdatum, o.EAGueltigBis, ISNULL(o.EnergieWarmwasser, 0)
FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
WHERE COALESCE(mig.fnLeer(o.Energieausweis), mig.fnLeer(o.Energieausweistyp), mig.fnLeer(o.Energieeffizienzklasse),
               mig.fnLeer(CAST(o.Energieverbrauchswert AS nvarchar(100))), mig.fnLeer(o.WesentlicherEnergietraeger), mig.fnLeer(o.Heizungsart),
               mig.fnLeer(CAST(o.BaujahrAnlagentechnik AS nvarchar(40))), CAST(o.EAAusstellungsdatum AS nvarchar(30)), CAST(o.EAGueltigBis AS nvarchar(30))) IS NOT NULL
   OR o.EnergieWarmwasser = 1;

-- Merkmale + Ausstattung
INSERT ref.Merkmal (Name, Gruppe, Sortierung)
SELECT DISTINCT t.t, N'Assetklasse', 900 FROM BauDorf.dbo.Objekt2 o CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(o.Merkmale, N',')) t
JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
WHERE t.t IS NOT NULL AND t.t NOT IN (SELECT Name FROM ref.Merkmal);
INSERT crm.ObjektMerkmal (ObjektId, MerkmalId)
SELECT DISTINCT ObjektId, MerkmalId FROM (
    SELECT ob.Id ObjektId, m.Id MerkmalId
    FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
    CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(o.Merkmale, N',')) t JOIN ref.Merkmal m ON m.Name = t.t
    UNION ALL
    SELECT ob.Id, m.Id
    FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
    CROSS APPLY (VALUES (N'Aufzug', o.Aufzug), (N'Barrierefrei', o.Barrierefrei), (N'Keller', o.Keller), (N'Gäste-WC', o.GaesteWC),
        (N'Einbauküche', o.Einbaukueche), (N'Balkon/Terrasse', o.BalkonTerrasse), (N'Loggia', o.Loggia), (N'Garten', o.Garten),
        (N'Denkmalschutz', o.Denkmalschutz), (N'Als Ferienwohnung nutzbar', o.AlsFerienwohnung), (N'Abstellraum', o.Abstellraum),
        (N'Kamin', o.Kamin), (N'Pool', o.Pool), (N'Sauna', o.Sauna), (N'Alarmanlage', o.Alarmanlage), (N'Wintergarten', o.Wintergarten),
        (N'Klimaanlage', o.Klimaanlage)) v(Name, Wert)
    JOIN ref.Merkmal m ON m.Name = v.Name
    WHERE v.Wert = 1) x;

-- Zielgruppen
INSERT ref.Kontaktrolle (Name, Sortierung)
SELECT DISTINCT t.t, 900 FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(CAST(o.Zielgruppe AS nvarchar(max)), N',')) t
WHERE t.t IS NOT NULL AND t.t NOT IN (SELECT Name FROM ref.Kontaktrolle);
INSERT crm.ObjektZielgruppe (ObjektId, KontaktrolleId)
SELECT DISTINCT ObjektId, KontaktrolleId FROM (
    SELECT ob.Id ObjektId, r.Id KontaktrolleId
    FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
    CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(CAST(o.Zielgruppe AS nvarchar(max)), N',')) t
    JOIN ref.Kontaktrolle r ON r.Name = t.t
    UNION ALL
    SELECT ob.Id, r.Id FROM BauDorf.dbo.ObjektZielgruppe z JOIN crm.Objekt ob ON ob.AltId = z.ObjektID
    JOIN BauDorf.dbo.tblZielgruppe zg ON zg.ZielgruppeID = z.ZielgruppeID JOIN ref.Kontaktrolle r ON r.Name = zg.Name) x;

-- Beteiligte Kontakte: strukturierte Verknüpfungen
INSERT crm.ObjektKontakt (ObjektId, KontaktId, Rolle)
SELECT DISTINCT ob.Id, x.KontaktId, CASE WHEN mig.fnLeer(l.Rolle) IN (N'Eigentum', N'Eigentümer') THEN N'Eigentümer' ELSE N'Ansprechpartner' END
FROM BauDorf.dbo.KundeObjektLink l JOIN crm.Objekt ob ON ob.AltId = l.Objekt2ID JOIN #k x ON x.KundeID = l.KundeID;

-- Freitext "Eigentümer" / "Verknüpfte Kontakte" → Kontakt zuordnen, wenn eindeutig; sonst als Notiz am Objekt
DECLARE @frei TABLE (ObjektId int, Rolle nvarchar(30), Text nvarchar(400), Name nvarchar(400), Firma nvarchar(400), KontaktId int NULL);
INSERT @frei (ObjektId, Rolle, Text, Name, Firma)
SELECT ob.Id, N'Eigentümer', t.t, t.t, NULL
FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(o.Eigentuemer, N';')) t WHERE t.t IS NOT NULL;
INSERT @frei (ObjektId, Rolle, Text, Name, Firma)
SELECT ob.Id, N'Ansprechpartner', t.t,
       mig.fnLeer(LEFT(t.t, CHARINDEX(N'(', t.t + N'(') - 1)),
       CASE WHEN CHARINDEX(N'(', t.t) > 0 THEN mig.fnLeer(REPLACE(SUBSTRING(t.t, CHARINDEX(N'(', t.t) + 1, 400), N')', N'')) END
FROM BauDorf.dbo.Objekt2 o JOIN crm.Objekt ob ON ob.AltId = o.Objekt2ID
CROSS APPLY (SELECT mig.fnLeer(value) t FROM STRING_SPLIT(o.VerknuepfteKontakte, N';')) t WHERE t.t IS NOT NULL;

UPDATE f SET KontaktId = m.KontaktId
FROM @frei f
CROSS APPLY (SELECT MIN(k.Id) KontaktId, COUNT(*) n
             FROM crm.Kontakt k LEFT JOIN crm.Kontakt fa ON fa.Id = k.FirmaId
             WHERE (k.Kontaktart = N'Unternehmen' AND f.Firma IS NULL AND k.Firmenname = f.Name)
                OR (k.Kontaktart = N'Person'
                    AND (CONCAT(k.Vorname, N' ', k.Nachname) = f.Name OR CONCAT(k.Nachname, N' ', k.Vorname) = f.Name OR k.Nachname = f.Name)
                    AND (f.Firma IS NULL OR fa.Firmenname LIKE f.Firma + N'%'))) m
WHERE m.n = 1;

INSERT crm.ObjektKontakt (ObjektId, KontaktId, Rolle)
SELECT DISTINCT f.ObjektId, f.KontaktId, f.Rolle FROM @frei f
WHERE f.KontaktId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM crm.ObjektKontakt x WHERE x.ObjektId = f.ObjektId AND x.KontaktId = f.KontaktId AND x.Rolle = f.Rolle);
UPDATE ob SET InterneNotiz = CONCAT_WS(CHAR(10), ob.InterneNotiz, r.Txt)
FROM crm.Objekt ob
JOIN (SELECT ObjektId, STRING_AGG(CAST(CASE Rolle WHEN N'Eigentümer' THEN N'Eigentümer (Altsystem): ' ELSE N'Verknüpfter Kontakt (Altsystem): ' END + Text AS nvarchar(max)), CHAR(10)) Txt
      FROM @frei WHERE KontaktId IS NULL GROUP BY ObjektId) r ON r.ObjektId = ob.Id;

-- Dateien, Verlauf
INSERT crm.Datei (ObjektId, Kategorie, Dateiname, Pfad, GroesseKb, HochgeladenAm, HochgeladenVon, AltQuelle, AltId)
SELECT ob.Id, mig.fnLeer(m.Typ), m.DateiName, m.DateiPfad, m.GroesseKB, m.HochgeladenAm, mig.fnLeer(m.Benutzer), N'Objekt2Medien', m.MedienID
FROM BauDorf.dbo.Objekt2Medien m JOIN crm.Objekt ob ON ob.AltId = m.Objekt2ID;
INSERT crm.Verlauf (Entitaet, EntitaetId, Zeitpunkt, Benutzer, Aktion, Details, AltQuelle, AltId)
SELECT N'Objekt', ob.Id, h.Zeitpunkt, mig.fnLeer(h.Benutzer), mig.fnLeer(h.Aktion), mig.fnLeer(h.Details), N'Objekt2Historie', h.HistID
FROM BauDorf.dbo.Objekt2Historie h JOIN crm.Objekt ob ON ob.AltId = h.Objekt2ID;

/* =====================================================================================
   F) Aktivitäten
   ===================================================================================== */
DECLARE @kat TABLE (Roh nvarchar(200) PRIMARY KEY, Id int);
INSERT @kat
SELECT r.Roh, k.Id FROM (
    SELECT DISTINCT mig.fnLeer(Kategorie) Roh FROM BauDorf.dbo.Aufgaben WHERE mig.fnLeer(Kategorie) IS NOT NULL
    UNION SELECT mig.fnLeer(Kategorie) FROM BauDorf.dbo.ObjektTermine WHERE mig.fnLeer(Kategorie) IS NOT NULL
    UNION SELECT mig.fnLeer(Kategorie) FROM BauDorf.dbo.Objekt2Aktivitaet WHERE mig.fnLeer(Kategorie) IS NOT NULL) r
JOIN ref.Aktivitaetskategorie k ON k.Name = CASE WHEN r.Roh LIKE N'[0-9][0-9][0-9] %' THEN LTRIM(SUBSTRING(r.Roh, 5, 100)) ELSE r.Roh END;
DECLARE @wv int = (SELECT Id FROM ref.Aktivitaetskategorie WHERE Name = N'Wiedervorlage');

-- Aufgaben
INSERT crm.Aktivitaet (Typ, KategorieId, Titel, Beschreibung, KontaktId, ObjektId, FaelligAm, Erledigt, ErstelltVon, ErstelltAm, AltQuelle, AltId)
SELECT N'Aufgabe', kt.Id,
       LEFT(COALESCE(mig.fnLeer(a.Titel), CASE WHEN mig.fnLeer(a.Kategorie) LIKE N'[0-9][0-9][0-9] %' THEN LTRIM(SUBSTRING(mig.fnLeer(a.Kategorie), 5, 100)) ELSE mig.fnLeer(a.Kategorie) END, N'Aufgabe'), 300),
       NULLIF(CONCAT_WS(CHAR(10), mig.fnLeer(a.Beschreibung),
              N'Merkmale: ' + mig.fnLeer(a.Merkmale), N'Projekt: ' + mig.fnLeer(a.Projekt)), N''),
       x.KontaktId, ob.Id,
       CASE WHEN TRY_CONVERT(time, mig.fnLeer(a.FaelligZeit)) IS NOT NULL
            THEN DATEADD(minute, DATEDIFF(minute, CAST('00:00' AS time), TRY_CONVERT(time, mig.fnLeer(a.FaelligZeit))), CAST(CAST(a.Faellig AS date) AS datetime2(0)))
            ELSE a.Faellig END,
       ISNULL(a.Erledigt, 0), mig.fnLeer(a.Benutzer), a.ErstellDatum, N'Aufgaben', a.AufgabeID
FROM BauDorf.dbo.Aufgaben a
LEFT JOIN #k x ON x.KundeID = a.KundeID
LEFT JOIN crm.Objekt ob ON ob.AltId = a.Objekt2ID
LEFT JOIN @kat kt ON kt.Roh = mig.fnLeer(a.Kategorie);

-- Termine (aktueller Teil)
INSERT crm.Aktivitaet (Typ, KategorieId, Titel, Beschreibung, KontaktId, ObjektId, Beginn, Ende, Ort, Erledigt, ErstelltVon, AltQuelle, AltId)
SELECT N'Termin', kt.Id, LEFT(COALESCE(mig.fnLeer(t.Betreff), N'Termin'), 300),
       NULLIF(CONCAT_WS(CHAR(10), mig.fnLeer(t.Notiz), N'Merkmale: ' + mig.fnLeer(t.Merkmale), N'Projekt: ' + mig.fnLeer(t.Projekt),
              N'Teilnehmer: ' + mig.fnLeer(t.Teilnehmer), N'Status: ' + mig.fnLeer(t.Status)), N''),
       x.KontaktId, ob.Id,
       CASE WHEN TRY_CONVERT(time, mig.fnLeer(t.Uhrzeit)) IS NOT NULL
            THEN DATEADD(minute, DATEDIFF(minute, CAST('00:00' AS time), TRY_CONVERT(time, mig.fnLeer(t.Uhrzeit))), CAST(CAST(t.Datum AS date) AS datetime2(0)))
            ELSE t.Datum END,
       CASE WHEN TRY_CONVERT(time, mig.fnLeer(t.UhrzeitBis)) IS NOT NULL
            THEN DATEADD(minute, DATEDIFF(minute, CAST('00:00' AS time), TRY_CONVERT(time, mig.fnLeer(t.UhrzeitBis))), CAST(CAST(t.Datum AS date) AS datetime2(0))) END,
       mig.fnLeer(t.Ort), CASE WHEN t.Datum < SYSDATETIME() THEN 1 ELSE 0 END, mig.fnLeer(t.Benutzer), N'ObjektTermine', t.ID
FROM BauDorf.dbo.ObjektTermine t
JOIN mig.Quelldatensatz q ON q.Quelltabelle = N'ObjektTermine' AND q.QuellId = CAST(t.ID AS nvarchar(50)) AND q.Behandlung = N'übernommen'
LEFT JOIN #k x ON x.KundeID = t.KundenID
LEFT JOIN crm.Objekt ob ON ob.AltId = t.Objekt2ID
LEFT JOIN @kat kt ON kt.Roh = mig.fnLeer(t.Kategorie);

INSERT crm.Aktivitaet (Typ, KategorieId, Titel, Beschreibung, KontaktId, ObjektId, Beginn, Ende, Ort, Erledigt, Zustaendig, ErstelltVon, ErstelltAm, AltQuelle, AltId)
SELECT N'Termin', kt.Id, LEFT(COALESCE(mig.fnLeer(a.Titel), N'Termin'), 300),
       NULLIF(CONCAT_WS(CHAR(10), mig.fnLeer(a.Beschreibung), N'Gesprächspartner: ' + mig.fnLeer(a.Kontakt)), N''),
       x.KontaktId, ob.Id, a.TerminVon, a.TerminBis, mig.fnLeer(a.Ort), CASE WHEN a.TerminVon < SYSDATETIME() THEN 1 ELSE 0 END,
       mig.fnLeer(a.ZugewiesenAn), mig.fnLeer(a.Benutzer), a.ErstelltAm, N'Objekt2Aktivitaet', a.AktID
FROM BauDorf.dbo.Objekt2Aktivitaet a
LEFT JOIN #k x ON x.KundeID = a.KundeID
LEFT JOIN crm.Objekt ob ON ob.AltId = a.Objekt2ID
LEFT JOIN @kat kt ON kt.Roh = mig.fnLeer(a.Kategorie);

-- Wiedervorlagen → Aufgaben der Kategorie "Wiedervorlage"
INSERT crm.Aktivitaet (Typ, KategorieId, Titel, Beschreibung, KontaktId, FaelligAm, Erledigt, AltQuelle, AltId)
SELECT N'Aufgabe', @wv, N'Wiedervorlage', mig.fnLeer(w.Notiz), x.KontaktId, w.WiedervorlageDatum, ISNULL(w.Erledigt, 0), N'Wiedervorlage', w.WiedervorlageID
FROM BauDorf.dbo.Wiedervorlage w LEFT JOIN #k x ON x.KundeID = w.KundeID;
INSERT crm.Aktivitaet (Typ, KategorieId, Titel, KontaktId, FaelligAm, AltQuelle, AltId)
SELECT N'Aufgabe', @wv, v.Titel, x.KontaktId, v.Datum, v.Quelle, k.KundeID
FROM mig.KundenQuelle k JOIN #k x ON x.KundeID = k.KundeID
CROSS APPLY (VALUES (N'Wiedervorlage', k.Wiedervorlage, N'Kunden.Wiedervorlage'), (N'Follow-up', k.FollowupDatum, N'Kunden.FollowupDatum')) v(Titel, Datum, Quelle)
WHERE v.Datum IS NOT NULL;

-- Notizen der Kontakte
INSERT crm.Aktivitaet (Typ, Titel, Beschreibung, KontaktId, Erledigt, ErstelltAm, AltQuelle, AltId)
SELECT N'Notiz', v.Titel, v.Text, x.KontaktId, 1, k.ErstellDatum, v.Quelle, k.KundeID
FROM mig.KundenQuelle k JOIN #k x ON x.KundeID = k.KundeID
CROSS APPLY (VALUES (N'Notiz (Altsystem)', mig.fnLeer(k.Notizen), N'Kunden.Notizen'),
                    (N'Anmerkung (Altsystem)', mig.fnLeer(k.Anmerkung), N'Kunden.Anmerkung')) v(Titel, Text, Quelle)
WHERE v.Text IS NOT NULL;

/* =====================================================================================
   G) Restwerte: Inhalte aus Feldern, die im neuen Modell keine eigene Spalte haben,
      gehen als Notiz "Weitere Angaben (Altsystem)" an den Kontakt bzw. das Objekt.
   ===================================================================================== */
DECLARE @kundenZugeordnet TABLE (Spalte sysname PRIMARY KEY);
INSERT @kundenZugeordnet VALUES
 (N'KundeID'),(N'Herkunft'),(N'Vorname'),(N'Nachname'),(N'Telefon'),(N'Email'),(N'Adresse'),(N'Notizen'),(N'ErstellDatum'),(N'Firma'),
 (N'Str'),(N'PLZ'),(N'Ort'),(N'Land'),(N'Homepage'),(N'Webseite2'),(N'Anmerkung'),(N'MinWert'),(N'MaxWert'),(N'Lage'),(N'Umkreis'),
 (N'Pflege'),(N'Mikro'),(N'Oeffentliche'),(N'Gewerbe'),(N'Einzelhandel'),(N'Buero'),(N'Hotels'),(N'Aerztehaus'),(N'Denkmal'),
 (N'Kita'),(N'Parken'),(N'Logistik'),(N'Hallen'),(N'Grundstueck'),(N'Core'),(N'Forward'),(N'EKZ'),(N'Eigentumswohnung'),
 (N'Einfamilienhaus'),(N'Mehrfamilienhaus'),(N'Wohnanlage'),(N'WohnundGeschaftshaus'),(N'StationarePflege'),(N'BetreutesWohnen'),
 (N'OeffentlicheGebaude'),(N'Einkaufszentrum'),(N'Portfolio'),(N'Optimierer'),(N'Sanierer'),(N'Position'),(N'KontaktStatus'),
 (N'KundenTyp'),(N'IstEinkaeufer'),(N'IstVerkaeufer'),(N'Privatkunde'),
 (N'Ansprechpartner1Name'),(N'Ansprechpartner1Telefon'),(N'Ansprechpartner1Email'),(N'Ansprechpartner2Name'),(N'Ansprechpartner2Telefon'),
 (N'Ansprechpartner2Email'),(N'Ansprechpartner3Name'),(N'Ansprechpartner3Telefon'),(N'Ansprechpartner3Email'),
 (N'Wiedervorlage'),(N'FollowupDatum'),(N'Mobil'),(N'BueroTelefon'),(N'BueroMobil'),(N'Nr'),(N'Anrede'),(N'Titel'),(N'Warnhinweis'),
 (N'Betreuer'),(N'Quelle'),(N'Archiviert'),(N'KontaktSperren'),(N'SpeichernBisDatum'),(N'KontakterlaubnisErteilt'),
 (N'NewsletterGewuenscht'),(N'ImmobilienmailingGewuenscht'),(N'Geburtsdatum'),(N'Merkmale');
DECLARE @kennzeichen TABLE (Spalte sysname PRIMARY KEY);
INSERT @kennzeichen VALUES (N'Bestandsartikel'),(N'Projektentwickler'),(N'Bautraeger'),(N'FamD'),(N'Fonds'),(N'PK'),(N'VersK'),
    (N'Aufteiler'),(N'GRWo'),(N'GRNeu'),(N'Wohnen'),(N'VerkauferIhrebOjekteWiederVerkauftOderNicht');

;WITH j AS (
    SELECT k.KundeID, x.[key] COLLATE DATABASE_DEFAULT Spalte, LTRIM(RTRIM(x.[value])) Wert, x.[type] Typ, col.column_id
    FROM mig.KundenQuelle k
    CROSS APPLY OPENJSON((SELECT k.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)) x
    JOIN sys.columns col ON col.object_id = OBJECT_ID(N'mig.KundenQuelle') AND col.name COLLATE DATABASE_DEFAULT = x.[key] COLLATE DATABASE_DEFAULT
    WHERE k.Herkunft IN (N'Kunden', N'Kunden_Backup') AND mig.fnJsonLeer(x.[value], x.[type]) = 0),
rest AS (
    SELECT j.* FROM j
    WHERE j.Spalte NOT IN (SELECT Spalte FROM @kundenZugeordnet)
      AND NOT (j.Spalte IN (SELECT Spalte FROM @kennzeichen) AND LOWER(j.Wert) IN (N'0', N'1', N'x'))
      AND NOT (j.Spalte = N'VerkauferIhrebOjekteWiederVerkauftOderNicht' AND j.Wert = N'Firmenkunde')
      AND NOT (j.Spalte = N'Faktor' AND TRY_CAST(j.Wert AS decimal(18,4)) IS NOT NULL)
      AND NOT (j.Spalte = N'Letztkontakt' AND mig.fnDatum(j.Wert) IS NOT NULL))
INSERT crm.Aktivitaet (Typ, Titel, Beschreibung, KontaktId, Erledigt, AltQuelle, AltId)
SELECT N'Notiz', N'Weitere Angaben (Altsystem)',
       STRING_AGG(CAST(r.Spalte + N': ' + CASE WHEN r.Typ = 3 THEN N'ja' ELSE r.Wert END AS nvarchar(max)), CHAR(10)) WITHIN GROUP (ORDER BY r.column_id),
       x.KontaktId, 1, N'Kunden.Rest', r.KundeID
FROM rest r JOIN #k x ON x.KundeID = r.KundeID
GROUP BY x.KontaktId, r.KundeID;

-- Importzeilen: alle Angaben außer Name/Firma/E-Mail/Telefon/Adresse als Notiz (Formate der Importe sind uneinheitlich)
;WITH j AS (
    SELECT z.Prio * 1000000 + z.Nr KundeID, z.Tab, x.[key] COLLATE DATABASE_DEFAULT Spalte, LTRIM(RTRIM(x.[value])) Wert, x.[type] Typ,
           ROW_NUMBER() OVER (PARTITION BY z.Tab, z.Nr ORDER BY (SELECT NULL)) Pos
    FROM mig.ImportZeile z
    JOIN mig.ImportAuswahl a ON a.Tab = z.Tab AND a.Nr = z.Nr AND a.Behandlung = N'übernommen'
    CROSS APPLY OPENJSON(z.Daten) x
    WHERE mig.fnJsonLeer(x.[value], x.[type]) = 0
      AND LTRIM(RTRIM(x.[key])) COLLATE DATABASE_DEFAULT NOT IN (N'ID', N'KundeID', N'Vorname', N'Nachname', N'Firma', N'Email', N'Mail', N'Telefon',
                                                                 N'Str', N'PLZ', N'Ort', N'Anschrift', N'AnschriftOrt', N'Anschrift Ort', N'Notizen', N'Anmerkung'))
INSERT crm.Aktivitaet (Typ, Titel, Beschreibung, KontaktId, Erledigt, AltQuelle, AltId)
SELECT N'Notiz', N'Weitere Angaben (Import ' + j.Tab + N')',
       STRING_AGG(CAST(LTRIM(RTRIM(j.Spalte)) + N': ' + CASE WHEN j.Typ = 3 THEN N'ja' ELSE j.Wert END AS nvarchar(max)), CHAR(10)) WITHIN GROUP (ORDER BY j.Pos),
       x.KontaktId, 1, N'Kunden.ImportRest', j.KundeID
FROM j JOIN #k x ON x.KundeID = j.KundeID
GROUP BY x.KontaktId, j.KundeID, j.Tab;

-- Objekte
DECLARE @objektZugeordnet TABLE (Spalte sysname PRIMARY KEY);
INSERT @objektZugeordnet VALUES
 (N'Objekt2ID'),(N'Einheitennummer'),(N'Projekt'),(N'Ueberschrift'),(N'Objektart'),(N'Nutzungsart'),(N'Status'),(N'Kategorie'),
 (N'Vermarktungsart'),(N'Strasse'),(N'Hausnummer'),(N'PLZ'),(N'Ort'),(N'Land'),(N'KoordinateLat'),(N'KoordinateLng'),
 (N'Baujahr'),(N'Letzte_Modernisierung'),(N'Letzte_Sanierung'),(N'Objektzustand'),(N'QualitaetAusstattung'),(N'Zimmer'),(N'Etage'),
 (N'Wohnflaeche'),(N'Nutzflaeche'),(N'Grundstuecksflaeche'),(N'Stellplatztyp'),(N'AnzahlParkplaetze'),(N'StellplatzPreis'),(N'VerfuegbarAb'),
 (N'Grundstueckstyp'),(N'Erschliessung'),(N'BebaubarNach'),(N'Kaufpreis'),(N'PreisAufAnfrage'),(N'PreisProQm'),
 (N'JNKM'),(N'JNKM_IST'),(N'JNKM_SOLL'),(N'BewertungVon'),(N'BewertungBis'),(N'RealisierterPreis'),(N'Vermittlungsdatum'),
 (N'Auftragsart'),(N'AuftragVon'),(N'AuftragBis'),(N'Laufzeit'),(N'AussenprovisionWert'),(N'AussenprovisionExpose'),
 (N'AussenprovisionExposeEinheit'),(N'InnenprovisionWert'),(N'InnenprovisionText'),(N'Gesamtprovision'),(N'Provisionshinweis'),
 (N'Objektbeschreibung'),(N'Lage'),(N'AusstattungText'),(N'InterneNotiz'),(N'Betreuer'),(N'Eigentuemer'),(N'VerknuepfteKontakte'),
 (N'ErstelltAm'),(N'Merkmale'),(N'Zielgruppe'),
 (N'Energieausweis'),(N'Energieausweistyp'),(N'Energieeffizienzklasse'),(N'Energieverbrauchswert'),(N'WesentlicherEnergietraeger'),
 (N'Heizungsart'),(N'BaujahrAnlagentechnik'),(N'EAAusstellungsdatum'),(N'EAGueltigBis'),(N'EnergieWarmwasser'),
 (N'Aufzug'),(N'Barrierefrei'),(N'Keller'),(N'GaesteWC'),(N'Einbaukueche'),(N'BalkonTerrasse'),(N'Loggia'),(N'Garten'),
 (N'Denkmalschutz'),(N'AlsFerienwohnung'),(N'Abstellraum'),(N'Kamin'),(N'Pool'),(N'Sauna'),(N'Alarmanlage'),(N'Wintergarten'),(N'Klimaanlage');

;WITH j AS (
    SELECT o.Objekt2ID, x.[key] COLLATE DATABASE_DEFAULT Spalte, LTRIM(RTRIM(x.[value])) Wert, x.[type] Typ, col.column_id
    FROM BauDorf.dbo.Objekt2 o
    CROSS APPLY OPENJSON((SELECT o.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)) x
    JOIN BauDorf.sys.columns col ON col.object_id = OBJECT_ID(N'BauDorf.dbo.Objekt2') AND col.name COLLATE DATABASE_DEFAULT = x.[key] COLLATE DATABASE_DEFAULT
    WHERE mig.fnJsonLeer(x.[value], x.[type]) = 0)
INSERT crm.Aktivitaet (Typ, Titel, Beschreibung, ObjektId, Erledigt, AltQuelle, AltId)
SELECT N'Notiz', N'Weitere Angaben (Altsystem)',
       STRING_AGG(CAST(j.Spalte + N': ' + CASE WHEN j.Typ = 3 THEN N'ja' ELSE j.Wert END AS nvarchar(max)), CHAR(10)) WITHIN GROUP (ORDER BY j.column_id),
       ob.Id, 1, N'Objekt2.Rest', j.Objekt2ID
FROM j JOIN crm.Objekt ob ON ob.AltId = j.Objekt2ID
WHERE j.Spalte NOT IN (SELECT Spalte FROM @objektZugeordnet)
GROUP BY ob.Id, j.Objekt2ID;

/* =====================================================================================
   H) Herkunft kennzeichnen (Sicherung / Import) und Hinweise setzen
   ===================================================================================== */
UPDATE c SET Warnhinweis = CONCAT_WS(CHAR(10), c.Warnhinweis,
        CASE WHEN x.Herkunft = N'Kunden_Backup' THEN N'Aus Altsicherung wiederhergestellt – auf Dublette prüfen.'
             ELSE N'Aus Importliste (' + x.Herkunft + N') übernommen – war nicht in der aktuellen Kontaktliste, bitte prüfen.' END)
FROM crm.Kontakt c JOIN #k x ON x.KontaktId = c.Id
WHERE x.Herkunft <> N'Kunden';

DECLARE @herkunft TABLE (KundeID int PRIMARY KEY, Herkunft nvarchar(30), AltId int);
INSERT @herkunft SELECT KundeID, Herkunft, KundeID % 1000000 FROM #k WHERE Herkunft <> N'Kunden';
UPDATE t SET AltQuelle = STUFF(t.AltQuelle, 1, 6, h.Herkunft), AltId = h.AltId
FROM crm.Kontakt t JOIN @herkunft h ON h.KundeID = t.AltId WHERE t.AltQuelle LIKE N'Kunden%';
UPDATE t SET AltQuelle = STUFF(t.AltQuelle, 1, 6, h.Herkunft), AltId = h.AltId
FROM crm.Aktivitaet t JOIN @herkunft h ON h.KundeID = t.AltId WHERE t.AltQuelle LIKE N'Kunden%';
UPDATE t SET AltQuelle = STUFF(t.AltQuelle, 1, 6, h.Herkunft), AltId = h.AltId
FROM crm.Suchprofil t JOIN @herkunft h ON h.KundeID = t.AltId WHERE t.AltQuelle LIKE N'Kunden%';
UPDATE t SET Quelltabelle = h.Herkunft, QuellId = h.AltId
FROM mig.IdZuordnung t JOIN @herkunft h ON h.KundeID = t.QuellId WHERE t.Quelltabelle = N'Kunden';

COMMIT TRANSACTION;
PRINT 'Migration abgeschlossen.';
GO
