/* =====================================================================================
   BaudorfCRM — Datenmodell (Version 2, bereinigt)

   Grundsätze
   - Party-Modell: Personen und Unternehmen sind beide "Kontakt" (Kontaktart).
     Eine Person gehört über FirmaId zu ihrem Unternehmen. Kommunikation, Adressen,
     Rollen, Merkmale, Aktivitäten funktionieren für beide gleich.
   - Keine Spalte ohne fachlichen Zweck; abgeleitete Werte (Faktor, Rendite, Anzeigename)
     sind berechnete Spalten.
   - Auswahllisten je fachlichem Begriff eine eigene Tabelle im Schema "ref"
     (kein generisches "Lookup"-Sammelbecken).
   - Schema "mig": Protokoll der Übernahme (jede Quellzeile als JSON) — nach der Abnahme
     kann es archiviert oder entfernt werden.
   ===================================================================================== */
USE master;
GO
IF DB_ID(N'BaudorfCRM') IS NOT NULL
BEGIN
    ALTER DATABASE BaudorfCRM SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE BaudorfCRM;
END
GO
CREATE DATABASE BaudorfCRM COLLATE Latin1_General_CI_AS;
GO
USE BaudorfCRM;
GO
CREATE SCHEMA ref;
GO
CREATE SCHEMA crm;
GO
CREATE SCHEMA mig;
GO

/* =====================================================================================
   ref — Auswahllisten
   ===================================================================================== */
CREATE TABLE ref.Kontaktrolle (            -- Zielgruppe / Investorentyp: Bestandshalter, Family Office, Notar …
    Id          int IDENTITY CONSTRAINT PK_Kontaktrolle PRIMARY KEY,
    Name        nvarchar(80) NOT NULL CONSTRAINT UQ_Kontaktrolle UNIQUE,
    Sortierung  int NOT NULL CONSTRAINT DF_Kontaktrolle_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Kontaktrolle_Aktiv DEFAULT 1
);
CREATE TABLE ref.Merkmal (                 -- ein Katalog für Assetklassen, Anlagestrategien und Ausstattung
    Id          int IDENTITY CONSTRAINT PK_Merkmal PRIMARY KEY,
    Name        nvarchar(80) NOT NULL CONSTRAINT UQ_Merkmal UNIQUE,
    Gruppe      nvarchar(20) NOT NULL CONSTRAINT CK_Merkmal_Gruppe CHECK (Gruppe IN (N'Assetklasse', N'Strategie', N'Ausstattung')),
    Sortierung  int NOT NULL CONSTRAINT DF_Merkmal_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Merkmal_Aktiv DEFAULT 1
);
CREATE TABLE ref.Quelle (                  -- Herkunft eines Kontakts (Lead-Quelle)
    Id          int IDENTITY CONSTRAINT PK_Quelle PRIMARY KEY,
    Name        nvarchar(80) NOT NULL CONSTRAINT UQ_Quelle UNIQUE,
    Sortierung  int NOT NULL CONSTRAINT DF_Quelle_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Quelle_Aktiv DEFAULT 1
);
CREATE TABLE ref.Objektart (
    Id          int IDENTITY CONSTRAINT PK_Objektart PRIMARY KEY,
    Name        nvarchar(80) NOT NULL CONSTRAINT UQ_Objektart UNIQUE,
    Sortierung  int NOT NULL CONSTRAINT DF_Objektart_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Objektart_Aktiv DEFAULT 1
);
CREATE TABLE ref.Nutzungsart (
    Id          int IDENTITY CONSTRAINT PK_Nutzungsart PRIMARY KEY,
    Name        nvarchar(80) NOT NULL CONSTRAINT UQ_Nutzungsart UNIQUE,
    Sortierung  int NOT NULL CONSTRAINT DF_Nutzungsart_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Nutzungsart_Aktiv DEFAULT 1
);
CREATE TABLE ref.Objektstatus (
    Id          int IDENTITY CONSTRAINT PK_Objektstatus PRIMARY KEY,
    Name        nvarchar(80) NOT NULL CONSTRAINT UQ_Objektstatus UNIQUE,
    Sortierung  int NOT NULL CONSTRAINT DF_Objektstatus_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Objektstatus_Aktiv DEFAULT 1
);
CREATE TABLE ref.Dealphase (               -- Vertriebs-Pipeline
    Id           int IDENTITY CONSTRAINT PK_Dealphase PRIMARY KEY,
    Name         nvarchar(80) NOT NULL CONSTRAINT UQ_Dealphase UNIQUE,
    Sortierung   int NOT NULL CONSTRAINT DF_Dealphase_Sort DEFAULT 0,
    IstAbschluss bit NOT NULL CONSTRAINT DF_Dealphase_Abschluss DEFAULT 0,
    IstVerloren  bit NOT NULL CONSTRAINT DF_Dealphase_Verloren DEFAULT 0,
    Aktiv        bit NOT NULL CONSTRAINT DF_Dealphase_Aktiv DEFAULT 1
);
CREATE TABLE ref.Absagegrund (
    Id          int IDENTITY CONSTRAINT PK_Absagegrund PRIMARY KEY,
    Name        nvarchar(120) NOT NULL CONSTRAINT UQ_Absagegrund UNIQUE,
    Sortierung  int NOT NULL CONSTRAINT DF_Absagegrund_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Absagegrund_Aktiv DEFAULT 1
);
CREATE TABLE ref.Aktivitaetskategorie (    -- Besichtigung, Exposé senden, Rückrufbitte, Wiedervorlage …
    Id          int IDENTITY CONSTRAINT PK_Aktivitaetskategorie PRIMARY KEY,
    Name        nvarchar(80) NOT NULL CONSTRAINT UQ_Aktivitaetskategorie UNIQUE,
    Sortierung  int NOT NULL CONSTRAINT DF_Aktivitaetskategorie_Sort DEFAULT 0,
    Aktiv       bit NOT NULL CONSTRAINT DF_Aktivitaetskategorie_Aktiv DEFAULT 1
);
CREATE TABLE ref.Postleitzahl (            -- für Umkreissuche und Ortsvorschläge
    Plz         char(5) NOT NULL CONSTRAINT PK_Postleitzahl PRIMARY KEY,
    Ort         nvarchar(150) NULL,
    Kreis       nvarchar(150) NULL,
    Bundesland  nvarchar(60) NULL,
    Breite      decimal(9,6) NULL,
    Laenge      decimal(9,6) NULL
);

/* =====================================================================================
   crm — Kontakte (Party-Modell)
   ===================================================================================== */
CREATE TABLE crm.Kontakt (
    Id                 int IDENTITY CONSTRAINT PK_Kontakt PRIMARY KEY,
    Kontaktart         nvarchar(12) NOT NULL CONSTRAINT CK_Kontakt_Art CHECK (Kontaktart IN (N'Person', N'Unternehmen')),
    FirmaId            int NULL CONSTRAINT FK_Kontakt_Firma REFERENCES crm.Kontakt(Id),
    Firmenname         nvarchar(300) NULL,
    Anrede             nvarchar(20) NULL,
    Titel              nvarchar(40) NULL,
    Vorname            nvarchar(150) NULL,
    Nachname           nvarchar(150) NULL,
    Position           nvarchar(150) NULL,
    Geburtsdatum       date NULL,
    QuelleId           int NULL CONSTRAINT FK_Kontakt_Quelle REFERENCES ref.Quelle(Id),
    Zustaendig         nvarchar(100) NULL,           -- betreuender Mitarbeiter
    Warnhinweis        nvarchar(1000) NULL,
    LetzterKontaktAm   date NULL,
    Werbeeinwilligung  bit NOT NULL CONSTRAINT DF_Kontakt_Werbe DEFAULT 0,   -- DSGVO: Einwilligung in Werbung/Newsletter
    Gesperrt           bit NOT NULL CONSTRAINT DF_Kontakt_Gesperrt DEFAULT 0, -- DSGVO: Widerspruch / nicht mehr kontaktieren
    SpeichernBis       date NULL,                                             -- DSGVO: Löschfrist
    Archiviert         bit NOT NULL CONSTRAINT DF_Kontakt_Archiviert DEFAULT 0,
    Anzeigename        AS (CASE WHEN Kontaktart = N'Unternehmen' THEN Firmenname
                                ELSE LTRIM(CONCAT(Titel + N' ', Vorname + N' ', Nachname)) END),
    AltQuelle          nvarchar(60) NULL,
    AltId              int NULL,
    AltNr              nvarchar(20) NULL,
    ErstelltAm         datetime2(0) NULL CONSTRAINT DF_Kontakt_Erstellt DEFAULT SYSDATETIME(),
    GeaendertAm        datetime2(0) NULL,
    CONSTRAINT CK_Kontakt_Name CHECK (
        (Kontaktart = N'Unternehmen' AND Firmenname IS NOT NULL AND FirmaId IS NULL AND Vorname IS NULL AND Nachname IS NULL)
     OR (Kontaktart = N'Person' AND COALESCE(Vorname, Nachname) IS NOT NULL AND Firmenname IS NULL))
);
CREATE INDEX IX_Kontakt_Firma ON crm.Kontakt (FirmaId) WHERE FirmaId IS NOT NULL;
CREATE INDEX IX_Kontakt_Nachname ON crm.Kontakt (Nachname, Vorname);
CREATE INDEX IX_Kontakt_Firmenname ON crm.Kontakt (Firmenname) WHERE Firmenname IS NOT NULL;
CREATE UNIQUE INDEX UX_Kontakt_Alt ON crm.Kontakt (AltQuelle, AltId) WHERE AltId IS NOT NULL;

CREATE TABLE crm.Kommunikation (
    Id          int IDENTITY CONSTRAINT PK_Kommunikation PRIMARY KEY,
    KontaktId   int NOT NULL CONSTRAINT FK_Kommunikation_Kontakt REFERENCES crm.Kontakt(Id) ON DELETE CASCADE,
    Kanal       nvarchar(10) NOT NULL CONSTRAINT CK_Kommunikation_Kanal CHECK (Kanal IN (N'Telefon', N'Mobil', N'E-Mail', N'Webseite', N'Fax')),
    Wert        nvarchar(400) NOT NULL,
    Bezeichnung nvarchar(80) NULL,          -- z. B. "Büro", "Ansprechpartner 2"
    IstPrimaer  bit NOT NULL CONSTRAINT DF_Kommunikation_Primaer DEFAULT 0
);
CREATE INDEX IX_Kommunikation_Kontakt ON crm.Kommunikation (KontaktId);
CREATE INDEX IX_Kommunikation_Wert ON crm.Kommunikation (Kanal, Wert);

CREATE TABLE crm.Adresse (
    Id          int IDENTITY CONSTRAINT PK_Adresse PRIMARY KEY,
    KontaktId   int NOT NULL CONSTRAINT FK_Adresse_Kontakt REFERENCES crm.Kontakt(Id) ON DELETE CASCADE,
    Adressart   nvarchar(15) NOT NULL CONSTRAINT CK_Adresse_Art CHECK (Adressart IN (N'Geschäftlich', N'Privat', N'Weitere')),
    Strasse     nvarchar(300) NULL,
    Plz         nvarchar(10) NULL,
    Ort         nvarchar(150) NULL,
    Land        nvarchar(80) NULL,
    IstPrimaer  bit NOT NULL CONSTRAINT DF_Adresse_Primaer DEFAULT 0
);
CREATE INDEX IX_Adresse_Kontakt ON crm.Adresse (KontaktId);

CREATE TABLE crm.KontaktRolle (
    KontaktId       int NOT NULL CONSTRAINT FK_KontaktRolle_Kontakt REFERENCES crm.Kontakt(Id) ON DELETE CASCADE,
    KontaktrolleId  int NOT NULL CONSTRAINT FK_KontaktRolle_Rolle REFERENCES ref.Kontaktrolle(Id),
    Zusatz          nvarchar(200) NULL,     -- z. B. "Notar" bei Rolle "Dienstleister"
    CONSTRAINT PK_KontaktRolle PRIMARY KEY (KontaktId, KontaktrolleId)
);
CREATE TABLE crm.KontaktMerkmal (           -- Ankaufsinteresse: Assetklassen / Strategien
    KontaktId   int NOT NULL CONSTRAINT FK_KontaktMerkmal_Kontakt REFERENCES crm.Kontakt(Id) ON DELETE CASCADE,
    MerkmalId   int NOT NULL CONSTRAINT FK_KontaktMerkmal_Merkmal REFERENCES ref.Merkmal(Id),
    CONSTRAINT PK_KontaktMerkmal PRIMARY KEY (KontaktId, MerkmalId)
);
CREATE TABLE crm.KontaktBeziehung (         -- Beziehungen außerhalb "Person gehört zu Firma"
    Id              int IDENTITY CONSTRAINT PK_KontaktBeziehung PRIMARY KEY,
    KontaktId       int NOT NULL CONSTRAINT FK_KontaktBeziehung_Von REFERENCES crm.Kontakt(Id),
    ZielKontaktId   int NOT NULL CONSTRAINT FK_KontaktBeziehung_Zu REFERENCES crm.Kontakt(Id),
    Beziehungsart   nvarchar(60) NOT NULL,
    CONSTRAINT CK_KontaktBeziehung_Selbst CHECK (KontaktId <> ZielKontaktId),
    CONSTRAINT UQ_KontaktBeziehung UNIQUE (KontaktId, ZielKontaktId, Beziehungsart)
);

/* ---------- Suchprofile (Ankaufskriterien) ---------- */
CREATE TABLE crm.Suchprofil (
    Id              int IDENTITY CONSTRAINT PK_Suchprofil PRIMARY KEY,
    KontaktId       int NOT NULL CONSTRAINT FK_Suchprofil_Kontakt REFERENCES crm.Kontakt(Id) ON DELETE CASCADE,
    Bezeichnung     nvarchar(200) NULL,
    Aktiv           bit NOT NULL CONSTRAINT DF_Suchprofil_Aktiv DEFAULT 1,
    Vermarktungsart nvarchar(10) NULL CONSTRAINT CK_Suchprofil_Vermarktung CHECK (Vermarktungsart IN (N'Kauf', N'Miete')),
    Orte            nvarchar(max) NULL,
    Regionen        nvarchar(max) NULL,
    RadiusKm        int NULL,
    RadiusOrt       nvarchar(200) NULL,
    KaufpreisVon    decimal(18,2) NULL,
    KaufpreisBis    decimal(18,2) NULL,
    FlaecheVon      decimal(12,2) NULL,
    FlaecheBis      decimal(12,2) NULL,
    FaktorVon       decimal(9,2) NULL,
    FaktorBis       decimal(9,2) NULL,
    Notiz           nvarchar(max) NULL,
    AltQuelle       nvarchar(60) NULL,
    AltId           int NULL,
    ErstelltAm      datetime2(0) NULL CONSTRAINT DF_Suchprofil_Erstellt DEFAULT SYSDATETIME()
);
CREATE INDEX IX_Suchprofil_Kontakt ON crm.Suchprofil (KontaktId);
CREATE TABLE crm.SuchprofilMerkmal (
    SuchprofilId    int NOT NULL CONSTRAINT FK_SuchprofilMerkmal_Suchprofil REFERENCES crm.Suchprofil(Id) ON DELETE CASCADE,
    MerkmalId       int NOT NULL CONSTRAINT FK_SuchprofilMerkmal_Merkmal REFERENCES ref.Merkmal(Id),
    CONSTRAINT PK_SuchprofilMerkmal PRIMARY KEY (SuchprofilId, MerkmalId)
);
CREATE TABLE crm.SuchprofilObjektart (
    SuchprofilId    int NOT NULL CONSTRAINT FK_SuchprofilObjektart_Suchprofil REFERENCES crm.Suchprofil(Id) ON DELETE CASCADE,
    ObjektartId     int NOT NULL CONSTRAINT FK_SuchprofilObjektart_Objektart REFERENCES ref.Objektart(Id),
    CONSTRAINT PK_SuchprofilObjektart PRIMARY KEY (SuchprofilId, ObjektartId)
);

/* =====================================================================================
   crm — Objekte
   ===================================================================================== */
CREATE TABLE crm.Objekt (
    Id                       int IDENTITY CONSTRAINT PK_Objekt PRIMARY KEY,
    Objektnummer             nvarchar(60) NULL,      -- interne Referenz
    Bezeichnung              nvarchar(200) NULL,     -- interner Kurzname / Projektname
    Titel                    nvarchar(300) NULL,     -- Exposé-Überschrift
    ObjektartId              int NULL CONSTRAINT FK_Objekt_Objektart REFERENCES ref.Objektart(Id),
    NutzungsartId            int NULL CONSTRAINT FK_Objekt_Nutzungsart REFERENCES ref.Nutzungsart(Id),
    ObjektstatusId           int NULL CONSTRAINT FK_Objekt_Objektstatus REFERENCES ref.Objektstatus(Id),
    Vermarktungsart          nvarchar(10) NULL CONSTRAINT CK_Objekt_Vermarktung CHECK (Vermarktungsart IN (N'Kauf', N'Miete')),
    -- Lage
    Strasse                  nvarchar(200) NULL,
    Hausnummer               nvarchar(20) NULL,
    Plz                      nvarchar(10) NULL,
    Ort                      nvarchar(150) NULL,
    Land                     nvarchar(80) NULL,
    Breite                   decimal(9,6) NULL,
    Laenge                   decimal(9,6) NULL,
    -- Gebäude
    Baujahr                  smallint NULL,
    ModernisiertJahr         smallint NULL,
    SaniertJahr              smallint NULL,
    Objektzustand            nvarchar(100) NULL,
    Ausstattungsqualitaet    nvarchar(100) NULL,
    Zimmer                   decimal(6,1) NULL,
    Etage                    nvarchar(30) NULL,
    Wohnflaeche              decimal(12,2) NULL,
    Nutzflaeche              decimal(12,2) NULL,
    Grundstuecksflaeche      decimal(12,2) NULL,
    Stellplatz               nvarchar(100) NULL,
    VerfuegbarAb             nvarchar(60) NULL,
    -- Grundstück / Baurecht
    Grundstueckstyp          nvarchar(100) NULL,
    Erschliessung            nvarchar(100) NULL,
    Bebaubarkeit             nvarchar(200) NULL,
    -- Preis & Rendite
    Kaufpreis                decimal(18,2) NULL,
    PreisAufAnfrage          bit NOT NULL CONSTRAINT DF_Objekt_AufAnfrage DEFAULT 0,
    PreisProQm               decimal(12,2) NULL,
    JnkmIst                  decimal(18,2) NULL,     -- Jahresnettokaltmiete Ist
    JnkmSoll                 decimal(18,2) NULL,
    FaktorIst                AS (CAST(Kaufpreis / NULLIF(JnkmIst, 0) AS decimal(9,2))),
    RenditeIstProzent        AS (CAST(100 * JnkmIst / NULLIF(Kaufpreis, 0) AS decimal(9,2))),
    WertVon                  decimal(18,2) NULL,     -- Bewertung / Wertermittlung
    WertBis                  decimal(18,2) NULL,
    RealisierterPreis        decimal(18,2) NULL,
    VerkauftAm               date NULL,
    -- Maklerauftrag
    Auftragsart              nvarchar(40) NULL,
    AuftragVon               date NULL,
    AuftragBis               date NULL,
    AuftragLaufzeit          nvarchar(60) NULL,
    Provision                nvarchar(100) NULL,
    Provisionshinweis        nvarchar(1000) NULL,
    -- Texte
    Objektbeschreibung       nvarchar(max) NULL,
    Lagebeschreibung         nvarchar(max) NULL,
    Ausstattungsbeschreibung nvarchar(max) NULL,
    InterneNotiz             nvarchar(max) NULL,
    Zustaendig               nvarchar(100) NULL,
    AltId                    int NULL,
    ErstelltAm               datetime2(0) NULL CONSTRAINT DF_Objekt_Erstellt DEFAULT SYSDATETIME(),
    GeaendertAm              datetime2(0) NULL
);
CREATE UNIQUE INDEX UX_Objekt_Alt ON crm.Objekt (AltId) WHERE AltId IS NOT NULL;

CREATE TABLE crm.Energieausweis (            -- 1:1 zum Objekt, Pflichtangaben nach GEG
    ObjektId          int NOT NULL CONSTRAINT PK_Energieausweis PRIMARY KEY
                      CONSTRAINT FK_Energieausweis_Objekt REFERENCES crm.Objekt(Id) ON DELETE CASCADE,
    Status            nvarchar(100) NULL,    -- liegt vor / nicht erforderlich / in Erstellung
    Ausweisart        nvarchar(60) NULL,     -- Bedarfs- / Verbrauchsausweis
    Effizienzklasse   nvarchar(10) NULL,
    Energiekennwert   nvarchar(60) NULL,
    Energietraeger    nvarchar(100) NULL,
    Heizungsart       nvarchar(100) NULL,
    BaujahrAnlage     nvarchar(20) NULL,
    AusgestelltAm     date NULL,
    GueltigBis        date NULL,
    InklWarmwasser    bit NOT NULL CONSTRAINT DF_Energieausweis_WW DEFAULT 0
);
CREATE TABLE crm.ObjektKontakt (
    ObjektId    int NOT NULL CONSTRAINT FK_ObjektKontakt_Objekt REFERENCES crm.Objekt(Id) ON DELETE CASCADE,
    KontaktId   int NOT NULL CONSTRAINT FK_ObjektKontakt_Kontakt REFERENCES crm.Kontakt(Id),
    Rolle       nvarchar(30) NOT NULL CONSTRAINT CK_ObjektKontakt_Rolle CHECK (Rolle IN (N'Eigentümer', N'Ansprechpartner', N'Verwalter', N'Tippgeber')),
    CONSTRAINT PK_ObjektKontakt PRIMARY KEY (ObjektId, KontaktId, Rolle)
);
CREATE TABLE crm.ObjektMerkmal (             -- Assetklasse, Strategie und Ausstattung des Objekts
    ObjektId    int NOT NULL CONSTRAINT FK_ObjektMerkmal_Objekt REFERENCES crm.Objekt(Id) ON DELETE CASCADE,
    MerkmalId   int NOT NULL CONSTRAINT FK_ObjektMerkmal_Merkmal REFERENCES ref.Merkmal(Id),
    CONSTRAINT PK_ObjektMerkmal PRIMARY KEY (ObjektId, MerkmalId)
);
CREATE TABLE crm.ObjektZielgruppe (          -- welche Investorentypen sollen das Angebot erhalten
    ObjektId        int NOT NULL CONSTRAINT FK_ObjektZielgruppe_Objekt REFERENCES crm.Objekt(Id) ON DELETE CASCADE,
    KontaktrolleId  int NOT NULL CONSTRAINT FK_ObjektZielgruppe_Rolle REFERENCES ref.Kontaktrolle(Id),
    CONSTRAINT PK_ObjektZielgruppe PRIMARY KEY (ObjektId, KontaktrolleId)
);

/* =====================================================================================
   crm — Vertrieb, Aktivitäten, Dateien, Verlauf
   ===================================================================================== */
CREATE TABLE crm.Deal (                      -- Interessent × Objekt in einer Pipeline-Phase
    Id              int IDENTITY CONSTRAINT PK_Deal PRIMARY KEY,
    KontaktId       int NOT NULL CONSTRAINT FK_Deal_Kontakt REFERENCES crm.Kontakt(Id),
    ObjektId        int NULL CONSTRAINT FK_Deal_Objekt REFERENCES crm.Objekt(Id),
    DealphaseId     int NOT NULL CONSTRAINT FK_Deal_Phase REFERENCES ref.Dealphase(Id),
    Angebotspreis   decimal(18,2) NULL,
    AbsagegrundId   int NULL CONSTRAINT FK_Deal_Absagegrund REFERENCES ref.Absagegrund(Id),
    Notiz           nvarchar(max) NULL,
    Zustaendig      nvarchar(100) NULL,
    AbgeschlossenAm date NULL,
    ErstelltAm      datetime2(0) NULL CONSTRAINT DF_Deal_Erstellt DEFAULT SYSDATETIME(),
    GeaendertAm     datetime2(0) NULL
);
CREATE INDEX IX_Deal_Objekt ON crm.Deal (ObjektId);
CREATE INDEX IX_Deal_Kontakt ON crm.Deal (KontaktId);

CREATE TABLE crm.Aktivitaet (                -- Zeitleiste: Aufgaben, Termine, Notizen
    Id              int IDENTITY CONSTRAINT PK_Aktivitaet PRIMARY KEY,
    Typ             nvarchar(10) NOT NULL CONSTRAINT CK_Aktivitaet_Typ CHECK (Typ IN (N'Aufgabe', N'Termin', N'Notiz')),
    KategorieId     int NULL CONSTRAINT FK_Aktivitaet_Kategorie REFERENCES ref.Aktivitaetskategorie(Id),
    Titel           nvarchar(300) NOT NULL,
    Beschreibung    nvarchar(max) NULL,
    KontaktId       int NULL CONSTRAINT FK_Aktivitaet_Kontakt REFERENCES crm.Kontakt(Id),
    ObjektId        int NULL CONSTRAINT FK_Aktivitaet_Objekt REFERENCES crm.Objekt(Id),
    DealId          int NULL CONSTRAINT FK_Aktivitaet_Deal REFERENCES crm.Deal(Id),
    FaelligAm       datetime2(0) NULL,       -- Aufgaben
    Beginn          datetime2(0) NULL,       -- Termine
    Ende            datetime2(0) NULL,
    Ort             nvarchar(200) NULL,
    Erledigt        bit NOT NULL CONSTRAINT DF_Aktivitaet_Erledigt DEFAULT 0,
    Zustaendig      nvarchar(100) NULL,
    ErstelltVon     nvarchar(100) NULL,
    ErstelltAm      datetime2(0) NULL CONSTRAINT DF_Aktivitaet_Erstellt DEFAULT SYSDATETIME(),
    AltQuelle       nvarchar(60) NULL,
    AltId           int NULL
);
CREATE INDEX IX_Aktivitaet_Kontakt ON crm.Aktivitaet (KontaktId) WHERE KontaktId IS NOT NULL;
CREATE INDEX IX_Aktivitaet_Objekt ON crm.Aktivitaet (ObjektId) WHERE ObjektId IS NOT NULL;
CREATE INDEX IX_Aktivitaet_Offen ON crm.Aktivitaet (FaelligAm) WHERE Erledigt = 0;

CREATE TABLE crm.Datei (
    Id              int IDENTITY CONSTRAINT PK_Datei PRIMARY KEY,
    KontaktId       int NULL CONSTRAINT FK_Datei_Kontakt REFERENCES crm.Kontakt(Id),
    ObjektId        int NULL CONSTRAINT FK_Datei_Objekt REFERENCES crm.Objekt(Id),
    Kategorie       nvarchar(60) NULL,       -- Bild, Grundriss, Exposé, Dokument …
    Dateiname       nvarchar(300) NOT NULL,
    Pfad            nvarchar(1000) NULL,
    GroesseKb       int NULL,
    HochgeladenAm   datetime2(0) NULL,
    HochgeladenVon  nvarchar(100) NULL,
    AltQuelle       nvarchar(60) NULL,
    AltId           int NULL,
    CONSTRAINT CK_Datei_Bezug CHECK (KontaktId IS NOT NULL OR ObjektId IS NOT NULL)
);

CREATE TABLE crm.Verlauf (                   -- Änderungsprotokoll
    Id          bigint IDENTITY CONSTRAINT PK_Verlauf PRIMARY KEY,
    Entitaet    nvarchar(30) NOT NULL,
    EntitaetId  int NOT NULL,
    Zeitpunkt   datetime2(0) NOT NULL,
    Benutzer    nvarchar(100) NULL,
    Aktion      nvarchar(400) NULL,
    Details     nvarchar(max) NULL,
    AltQuelle   nvarchar(60) NULL,
    AltId       int NULL
);
CREATE INDEX IX_Verlauf_Entitaet ON crm.Verlauf (Entitaet, EntitaetId);

/* =====================================================================================
   mig — Übernahmeprotokoll
   ===================================================================================== */
CREATE TABLE mig.Quelldatensatz (
    Id            bigint IDENTITY CONSTRAINT PK_Quelldatensatz PRIMARY KEY,
    Quelltabelle  sysname NOT NULL,
    QuellId       nvarchar(50) NULL,
    Behandlung    nvarchar(20) NOT NULL CONSTRAINT CK_Quelldatensatz_Behandlung CHECK (Behandlung IN (N'übernommen', N'archiviert', N'ausgeschlossen')),
    Begruendung   nvarchar(400) NULL,
    Daten         nvarchar(max) NOT NULL CONSTRAINT CK_Quelldatensatz_Json CHECK (ISJSON(Daten) = 1),
    MigriertAm    datetime2(0) NOT NULL CONSTRAINT DF_Quelldatensatz_Migriert DEFAULT SYSDATETIME()
);
CREATE INDEX IX_Quelldatensatz_Quelle ON mig.Quelldatensatz (Quelltabelle, QuellId);
CREATE TABLE mig.IdZuordnung (
    Quelltabelle  sysname NOT NULL,
    QuellId       int NOT NULL,
    Zieltabelle   sysname NOT NULL,
    ZielId        int NOT NULL,
    CONSTRAINT PK_IdZuordnung PRIMARY KEY (Quelltabelle, QuellId, Zieltabelle)
);
GO
