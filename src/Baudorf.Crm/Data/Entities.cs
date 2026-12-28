namespace Baudorf.Crm.Data;

// Abbildung des bestehenden Schemas (tools/crm-migration/04_postgres_schema.sql).
// Spalten mit GENERATED ALWAYS (Anzeigename, FaktorIst, RenditeIstProzent) sind nur lesbar.

/// <summary>Gemeinsame Form der einfachen Auswahllisten im Schema ref.</summary>
public abstract class Auswahl
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Sortierung { get; set; }
    public bool Aktiv { get; set; } = true;
}

public class Kontaktrolle : Auswahl;
public class Quelle : Auswahl;
public class Objektart : Auswahl;
public class Nutzungsart : Auswahl;
public class Objektstatus : Auswahl;
public class Absagegrund : Auswahl;
public class Aktivitaetskategorie : Auswahl;

public class Merkmal : Auswahl
{
    public string Gruppe { get; set; } = ""; // Assetklasse | Strategie | Ausstattung
}

public class Dealphase : Auswahl
{
    public bool IstAbschluss { get; set; }
    public bool IstVerloren { get; set; }
}

public static class Kontaktarten
{
    public const string Person = "Person";
    public const string Unternehmen = "Unternehmen";
}

public class Kontakt
{
    public int Id { get; set; }
    public string Kontaktart { get; set; } = Kontaktarten.Person;
    public int? FirmaId { get; set; }
    public Kontakt? Firma { get; set; }
    public string? Firmenname { get; set; }
    public string? Anrede { get; set; }
    public string? Titel { get; set; }
    public string? Vorname { get; set; }
    public string? Nachname { get; set; }
    public string? Position { get; set; }
    public DateOnly? Geburtsdatum { get; set; }
    public int? QuelleId { get; set; }
    public Quelle? Quelle { get; set; }
    public string? Zustaendig { get; set; }
    public string? Warnhinweis { get; set; }
    public DateOnly? LetzterKontaktAm { get; set; }
    public bool Werbeeinwilligung { get; set; }
    public bool Gesperrt { get; set; }
    public DateOnly? SpeichernBis { get; set; }
    public bool Archiviert { get; set; }
    public string? Anzeigename { get; private set; }
    public string? AltQuelle { get; set; }
    public int? AltId { get; set; }
    public string? AltNr { get; set; }
    public DateTime? ErstelltAm { get; set; }
    public DateTime? GeaendertAm { get; set; }

    public bool IstFirma => Kontaktart == Kontaktarten.Unternehmen;

    public List<Kontakt> Mitarbeiter { get; set; } = [];
    public List<Kommunikation> Kommunikation { get; set; } = [];
    public List<Adresse> Adressen { get; set; } = [];
    public List<KontaktRolle> Rollen { get; set; } = [];
    public List<KontaktMerkmal> Merkmale { get; set; } = [];
    public List<Suchprofil> Suchprofile { get; set; } = [];
    public List<Deal> Deals { get; set; } = [];
}

public static class Kanaele
{
    public const string Telefon = "Telefon";
    public const string Mobil = "Mobil";
    public const string EMail = "E-Mail";
    public const string Webseite = "Webseite";
    public const string Fax = "Fax";
    public static readonly string[] Alle = [Telefon, Mobil, EMail, Webseite, Fax];
}

public class Kommunikation
{
    public int Id { get; set; }
    public int KontaktId { get; set; }
    public string Kanal { get; set; } = Kanaele.EMail;
    public string Wert { get; set; } = "";
    public string? Bezeichnung { get; set; }
    public bool IstPrimaer { get; set; }
}

public class Adresse
{
    public int Id { get; set; }
    public int KontaktId { get; set; }
    public string Adressart { get; set; } = "Geschäftlich"; // Geschäftlich | Privat | Weitere
    public string? Strasse { get; set; }
    public string? Plz { get; set; }
    public string? Ort { get; set; }
    public string? Land { get; set; }
    public bool IstPrimaer { get; set; }
}

public class KontaktRolle
{
    public int KontaktId { get; set; }
    public int KontaktrolleId { get; set; }
    public Kontaktrolle Rolle { get; set; } = null!;
    public string? Zusatz { get; set; }
}

public class KontaktMerkmal
{
    public int KontaktId { get; set; }
    public int MerkmalId { get; set; }
    public Merkmal Merkmal { get; set; } = null!;
}

public class KontaktBeziehung
{
    public int Id { get; set; }
    public int KontaktId { get; set; }
    public Kontakt Kontakt { get; set; } = null!;
    public int ZielKontaktId { get; set; }
    public Kontakt ZielKontakt { get; set; } = null!;
    public string Beziehungsart { get; set; } = "";
}

public class Suchprofil
{
    public int Id { get; set; }
    public int KontaktId { get; set; }
    public Kontakt Kontakt { get; set; } = null!;
    public string? Bezeichnung { get; set; }
    public bool Aktiv { get; set; } = true;
    public string? Vermarktungsart { get; set; }
    public string? Orte { get; set; }
    public string? Regionen { get; set; }
    public int? RadiusKm { get; set; }
    public string? RadiusOrt { get; set; }
    public decimal? KaufpreisVon { get; set; }
    public decimal? KaufpreisBis { get; set; }
    public decimal? FlaecheVon { get; set; }
    public decimal? FlaecheBis { get; set; }
    public decimal? FaktorVon { get; set; }
    public decimal? FaktorBis { get; set; }
    public string? Notiz { get; set; }
    public string? AltQuelle { get; set; }
    public int? AltId { get; set; }
    public DateTime? ErstelltAm { get; set; }

    public List<SuchprofilMerkmal> Merkmale { get; set; } = [];
    public List<SuchprofilObjektart> Objektarten { get; set; } = [];
}

public class SuchprofilMerkmal
{
    public int SuchprofilId { get; set; }
    public int MerkmalId { get; set; }
    public Merkmal Merkmal { get; set; } = null!;
}

public class SuchprofilObjektart
{
    public int SuchprofilId { get; set; }
    public int ObjektartId { get; set; }
    public Objektart Objektart { get; set; } = null!;
}

public class Objekt
{
    public int Id { get; set; }
    public string? Objektnummer { get; set; }
    public string? Bezeichnung { get; set; }
    public string? Titel { get; set; }
    public int? ObjektartId { get; set; }
    public Objektart? Objektart { get; set; }
    public int? NutzungsartId { get; set; }
    public Nutzungsart? Nutzungsart { get; set; }
    public int? ObjektstatusId { get; set; }
    public Objektstatus? Objektstatus { get; set; }
    public string? Vermarktungsart { get; set; }
    public string? Strasse { get; set; }
    public string? Hausnummer { get; set; }
    public string? Plz { get; set; }
    public string? Ort { get; set; }
    public string? Land { get; set; }
    public decimal? Breite { get; set; }
    public decimal? Laenge { get; set; }
    public short? Baujahr { get; set; }
    public short? ModernisiertJahr { get; set; }
    public short? SaniertJahr { get; set; }
    public string? Objektzustand { get; set; }
    public string? Ausstattungsqualitaet { get; set; }
    public decimal? Zimmer { get; set; }
    public string? Etage { get; set; }
    public decimal? Wohnflaeche { get; set; }
    public decimal? Nutzflaeche { get; set; }
    public decimal? Grundstuecksflaeche { get; set; }
    public string? Stellplatz { get; set; }
    public string? VerfuegbarAb { get; set; }
    public string? Grundstueckstyp { get; set; }
    public string? Erschliessung { get; set; }
    public string? Bebaubarkeit { get; set; }
    public decimal? Kaufpreis { get; set; }
    public bool PreisAufAnfrage { get; set; }
    public decimal? PreisProQm { get; set; }
    public decimal? JnkmIst { get; set; }
    public decimal? JnkmSoll { get; set; }
    public decimal? FaktorIst { get; private set; }
    public decimal? RenditeIstProzent { get; private set; }
    public decimal? WertVon { get; set; }
    public decimal? WertBis { get; set; }
    public decimal? RealisierterPreis { get; set; }
    public DateOnly? VerkauftAm { get; set; }
    public string? Auftragsart { get; set; }
    public DateOnly? AuftragVon { get; set; }
    public DateOnly? AuftragBis { get; set; }
    public string? AuftragLaufzeit { get; set; }
    public string? Provision { get; set; }
    public string? Provisionshinweis { get; set; }
    public string? Objektbeschreibung { get; set; }
    public string? Lagebeschreibung { get; set; }
    public string? Ausstattungsbeschreibung { get; set; }
    public string? InterneNotiz { get; set; }
    public string? Zustaendig { get; set; }
    /// <summary>Inserat auf baudorf.de (Properties.Id in der Datenbank der Website). Von dort kommen die Fotos.</summary>
    public int? InseratId { get; set; }
    public int? AltId { get; set; }
    public DateTime? ErstelltAm { get; set; }
    public DateTime? GeaendertAm { get; set; }

    public Energieausweis? Energieausweis { get; set; }
    public List<ObjektKontakt> Kontakte { get; set; } = [];
    public List<ObjektMerkmal> Merkmale { get; set; } = [];
    public List<ObjektZielgruppe> Zielgruppen { get; set; } = [];
    public List<Deal> Deals { get; set; } = [];

    public string Anzeigename =>
        !string.IsNullOrWhiteSpace(Titel) ? Titel!
        : !string.IsNullOrWhiteSpace(Bezeichnung) ? Bezeichnung!
        : $"Objekt {Objektnummer ?? Id.ToString()}";

    public decimal? Flaeche => Wohnflaeche ?? Nutzflaeche ?? Grundstuecksflaeche;
}

public class Energieausweis
{
    public int ObjektId { get; set; }
    public string? Status { get; set; }
    public string? Ausweisart { get; set; }
    public string? Effizienzklasse { get; set; }
    public string? Energiekennwert { get; set; }
    public string? Energietraeger { get; set; }
    public string? Heizungsart { get; set; }
    public string? BaujahrAnlage { get; set; }
    public DateOnly? AusgestelltAm { get; set; }
    public DateOnly? GueltigBis { get; set; }
    public bool InklWarmwasser { get; set; }
}

public static class ObjektRollen
{
    public static readonly string[] Alle = ["Eigentümer", "Ansprechpartner", "Verwalter", "Tippgeber"];
}

public class ObjektKontakt
{
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    public int KontaktId { get; set; }
    public Kontakt Kontakt { get; set; } = null!;
    public string Rolle { get; set; } = "Eigentümer";
}

public class ObjektMerkmal
{
    public int ObjektId { get; set; }
    public int MerkmalId { get; set; }
    public Merkmal Merkmal { get; set; } = null!;
}

public class ObjektZielgruppe
{
    public int ObjektId { get; set; }
    public int KontaktrolleId { get; set; }
    public Kontaktrolle Rolle { get; set; } = null!;
}

public class Deal
{
    public int Id { get; set; }
    public int KontaktId { get; set; }
    public Kontakt Kontakt { get; set; } = null!;
    public int? ObjektId { get; set; }
    public Objekt? Objekt { get; set; }
    public int DealphaseId { get; set; }
    public Dealphase Phase { get; set; } = null!;
    public decimal? Angebotspreis { get; set; }
    public int? AbsagegrundId { get; set; }
    public Absagegrund? Absagegrund { get; set; }
    public string? Notiz { get; set; }
    public string? Zustaendig { get; set; }
    public DateOnly? AbgeschlossenAm { get; set; }
    public DateTime? ErstelltAm { get; set; }
    public DateTime? GeaendertAm { get; set; }
}

public static class AktivitaetTypen
{
    public const string Aufgabe = "Aufgabe";
    public const string Termin = "Termin";
    public const string Notiz = "Notiz";
}

public class Aktivitaet
{
    public int Id { get; set; }
    public string Typ { get; set; } = AktivitaetTypen.Notiz;
    public int? KategorieId { get; set; }
    public Aktivitaetskategorie? Kategorie { get; set; }
    public string Titel { get; set; } = "";
    public string? Beschreibung { get; set; }
    public int? KontaktId { get; set; }
    public Kontakt? Kontakt { get; set; }
    public int? ObjektId { get; set; }
    public Objekt? Objekt { get; set; }
    public int? DealId { get; set; }
    public Deal? Deal { get; set; }
    public DateTime? FaelligAm { get; set; }
    public DateTime? Beginn { get; set; }
    public DateTime? Ende { get; set; }
    public string? Ort { get; set; }
    public bool Erledigt { get; set; }
    public string? Zustaendig { get; set; }
    public string? ErstelltVon { get; set; }
    public DateTime? ErstelltAm { get; set; }
    /// <summary>Gemeinsame Kennung wiederkehrender Termine. Jeder Termin ist trotzdem ein eigener Eintrag.</summary>
    public Guid? SerieId { get; set; }
    public List<Erinnerung> Erinnerungen { get; set; } = [];
    public string? AltQuelle { get; set; }
    public int? AltId { get; set; }
}

public class Datei
{
    public int Id { get; set; }
    public int? KontaktId { get; set; }
    public int? ObjektId { get; set; }
    public string? Kategorie { get; set; }
    public string Dateiname { get; set; } = "";
    public string? Pfad { get; set; }
    public int? GroesseKb { get; set; }
    public DateTime? HochgeladenAm { get; set; }
    public string? HochgeladenVon { get; set; }
    public string? AltQuelle { get; set; }
    public int? AltId { get; set; }
}

public class Verlauf
{
    public long Id { get; set; }
    public string Entitaet { get; set; } = "";
    public int EntitaetId { get; set; }
    public DateTime Zeitpunkt { get; set; }
    public string? Benutzer { get; set; }
    public string? Aktion { get; set; }
    public string? Details { get; set; }
    public string? AltQuelle { get; set; }
    public int? AltId { get; set; }
}
