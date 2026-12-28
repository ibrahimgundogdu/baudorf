using System.ComponentModel.DataAnnotations;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services;

namespace Baudorf.Crm.Models;

// ---------- Übersicht
public sealed record PhaseSumme(Dealphase Phase, int Anzahl, decimal Summe);

public sealed class UebersichtVm
{
    public string Vorname { get; init; } = "";
    public int Kontakte { get; init; }
    public int KontakteNeu30 { get; init; }
    public int ObjekteAktiv { get; init; }
    public int ObjekteGesamt { get; init; }
    public int DealsOffen { get; init; }
    public decimal DealVolumen { get; init; }
    public int AufgabenOffen { get; init; }
    public int AufgabenUeberfaellig { get; init; }
    public List<Aktivitaet> MeineAufgaben { get; init; } = [];
    public List<PhaseSumme> Pipeline { get; init; } = [];
    public List<MatchErgebnis> Matches { get; init; } = [];
    public int MatchesGesamt { get; init; }
    public List<FeedEintrag> Feed { get; init; } = [];
    public List<Eingang> NeueEingaenge { get; init; } = [];
    public int EingaengeNeu { get; init; }
}

// ---------- Kontakte
public sealed class KontaktZeile
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public bool IstFirma { get; init; }
    public string? Firma { get; init; }
    public int? FirmaId { get; init; }
    public string? Position { get; init; }
    public string? Email { get; init; }
    public string? Telefon { get; init; }
    public string? Ort { get; init; }
    public List<string> Rollen { get; init; } = [];
    public DateOnly? LetzterKontakt { get; init; }
    public string? Zustaendig { get; init; }
    public bool Warnung { get; init; }
    public int Suchprofile { get; init; }
}

public sealed class EingaengeVm
{
    public string Filter { get; init; } = "offen";   // offen | neu | erledigt | widerruf
    public string? Quelle { get; init; }             // web | care
    public bool DarfCare { get; init; }
    public int Neu { get; init; }
    public int Offen { get; init; }
    public int Widerrufe { get; init; }
    public int Seite { get; init; } = 1;
    public int ProSeite { get; init; } = 50;
    public int Gesamt { get; init; }
    public List<Eingang> Zeilen { get; init; } = [];
    public int Seiten => Math.Max(1, (int)Math.Ceiling(Gesamt / (double)ProSeite));
}

public sealed record EingangVm(Eingang Eingang, List<Eingang> Weitere);

public sealed class KontakteVm
{
    public string? Q { get; init; }
    public string? Art { get; init; }
    public int? Rolle { get; init; }
    public int? Merkmal { get; init; }
    public string Sort { get; init; } = "name";
    public int Seite { get; init; } = 1;
    public int Gesamt { get; init; }
    public int ProSeite { get; init; } = 50;
    public int Personen { get; init; }
    public int Unternehmen { get; init; }
    public List<KontaktZeile> Zeilen { get; init; } = [];
    public List<Kontaktrolle> Rollen { get; init; } = [];
    public List<Merkmal> Merkmale { get; init; } = [];
    public int Seiten => Math.Max(1, (int)Math.Ceiling(Gesamt / (double)ProSeite));
}

public sealed class KontaktVm
{
    public Kontakt Kontakt { get; init; } = null!;
    public string Tab { get; init; } = "aktivitaet";
    public List<FeedEintrag> Feed { get; init; } = [];
    public List<Aktivitaet> OffeneAufgaben { get; init; } = [];
    public List<KontaktBeziehung> Beziehungen { get; init; } = [];
    public List<(Objekt Objekt, string Rolle)> Objekte { get; init; } = [];
    public List<MatchErgebnis> Matches { get; init; } = [];
    public List<Aktivitaetskategorie> Kategorien { get; init; } = [];
    public string? Email => Kontakt.Kommunikation.OrderByDescending(k => k.IstPrimaer).FirstOrDefault(k => k.Kanal == Kanaele.EMail)?.Wert;
    public string? Mobil => Kontakt.Kommunikation.OrderByDescending(k => k.IstPrimaer).FirstOrDefault(k => k.Kanal == Kanaele.Mobil)?.Wert;
    public string? Telefon => Kontakt.Kommunikation.OrderByDescending(k => k.IstPrimaer).FirstOrDefault(k => k.Kanal is Kanaele.Telefon or Kanaele.Mobil)?.Wert;
    public string? WhatsApp => WhatsAppNummer(Mobil);

    public static string? WhatsAppNummer(string? nr)
    {
        if (string.IsNullOrWhiteSpace(nr)) return null;
        var d = new string(nr.Where(char.IsDigit).ToArray());
        if (nr.TrimStart().StartsWith('+')) return d;
        if (d.StartsWith("00")) return d[2..];
        if (d.StartsWith('0')) return "49" + d[1..];
        return d.Length >= 8 ? d : null;
    }
}

public sealed class KontaktForm
{
    public int Id { get; set; }
    [Required] public string Kontaktart { get; set; } = Kontaktarten.Person;
    [StringLength(20)] public string? Anrede { get; set; }
    [StringLength(40)] public string? Titel { get; set; }
    [StringLength(150)] public string? Vorname { get; set; }
    [StringLength(150)] public string? Nachname { get; set; }
    [StringLength(300)] public string? Firmenname { get; set; }
    public int? FirmaId { get; set; }
    public string? FirmaName { get; set; }
    [StringLength(150)] public string? Position { get; set; }
    public DateOnly? Geburtsdatum { get; set; }
    public int? QuelleId { get; set; }
    [StringLength(100)] public string? Zustaendig { get; set; }
    [StringLength(1000)] public string? Warnhinweis { get; set; }
    public bool Werbeeinwilligung { get; set; }
    [EmailAddress(ErrorMessage = "Bitte eine gültige E-Mail-Adresse eingeben."), StringLength(400)] public string? Email { get; set; }
    [StringLength(400)] public string? Telefon { get; set; }
    [StringLength(400)] public string? Mobil { get; set; }
    [StringLength(400)] public string? Webseite { get; set; }
    [StringLength(300)] public string? Strasse { get; set; }
    [StringLength(10)] public string? Plz { get; set; }
    [StringLength(150)] public string? Ort { get; set; }
    [StringLength(80)] public string? Land { get; set; }
    public List<int> Rollen { get; set; } = [];
    public List<int> Merkmale { get; set; } = [];

    // Auswahllisten
    public List<Quelle> Quellen { get; set; } = [];
    public List<Kontaktrolle> AlleRollen { get; set; } = [];
    public List<Merkmal> AlleMerkmale { get; set; } = [];
}

// ---------- Objekte
public sealed class ObjektKarte
{
    public Objekt Objekt { get; init; } = null!;
    public string? Foto { get; init; }
    public int Interessenten { get; init; }
    public int Deals { get; init; }
}

public sealed class ObjekteVm
{
    public string? Q { get; init; }
    public int? Status { get; init; }
    public string Ansicht { get; init; } = "galerie";
    public List<ObjektKarte> Karten { get; init; } = [];
    public List<(Objektstatus Status, int Anzahl)> StatusListe { get; init; } = [];
    public int Gesamt { get; init; }
}

public sealed class ObjektVm
{
    public Objekt Objekt { get; init; } = null!;
    public Baudorf.Crm.Services.Web.ObjektInserat? Inserat { get; init; }
    public List<MatchErgebnis> Interessenten { get; init; } = [];
    public List<FeedEintrag> Feed { get; init; } = [];
    public List<Aktivitaet> OffeneAufgaben { get; init; } = [];
    public List<Aktivitaetskategorie> Kategorien { get; init; } = [];
    public int Dateien { get; init; }
}

public sealed class ObjektForm
{
    public int Id { get; set; }
    [StringLength(60)] public string? Objektnummer { get; set; }
    [Required(ErrorMessage = "Bitte einen Titel eingeben."), StringLength(300)] public string? Titel { get; set; }
    [StringLength(200)] public string? Bezeichnung { get; set; }
    public int? ObjektartId { get; set; }
    public int? NutzungsartId { get; set; }
    public int? ObjektstatusId { get; set; }
    public string? Vermarktungsart { get; set; } = "Kauf";
    [StringLength(200)] public string? Strasse { get; set; }
    [StringLength(20)] public string? Hausnummer { get; set; }
    [StringLength(10)] public string? Plz { get; set; }
    [StringLength(150)] public string? Ort { get; set; }
    [StringLength(80)] public string? Land { get; set; }
    [Range(1500, 2100)] public short? Baujahr { get; set; }
    [Range(1500, 2100)] public short? ModernisiertJahr { get; set; }
    [StringLength(100)] public string? Objektzustand { get; set; }
    public decimal? Zimmer { get; set; }
    public decimal? Wohnflaeche { get; set; }
    public decimal? Nutzflaeche { get; set; }
    public decimal? Grundstuecksflaeche { get; set; }
    public decimal? Kaufpreis { get; set; }
    public bool PreisAufAnfrage { get; set; }
    public decimal? JnkmIst { get; set; }
    public decimal? JnkmSoll { get; set; }
    [StringLength(100)] public string? Provision { get; set; }
    [StringLength(40)] public string? Auftragsart { get; set; }
    public DateOnly? AuftragBis { get; set; }
    [StringLength(100)] public string? Zustaendig { get; set; }
    public string? Objektbeschreibung { get; set; }
    public string? Lagebeschreibung { get; set; }
    public string? Ausstattungsbeschreibung { get; set; }
    public string? InterneNotiz { get; set; }
    public List<int> Merkmale { get; set; } = [];
    [StringLength(10)] public string? Effizienzklasse { get; set; }
    [StringLength(60)] public string? Energiekennwert { get; set; }
    [StringLength(100)] public string? Energietraeger { get; set; }
    public int? InseratId { get; set; }

    public List<(int Id, string Text)> Inserate { get; set; } = [];
    public List<Objektart> Objektarten { get; set; } = [];
    public List<Nutzungsart> Nutzungsarten { get; set; } = [];
    public List<Objektstatus> StatusListe { get; set; } = [];
    public List<Merkmal> AlleMerkmale { get; set; } = [];
}

// ---------- Deals
public sealed class DealSpalte
{
    public Dealphase Phase { get; init; } = null!;
    public List<Deal> Deals { get; init; } = [];
    public decimal Summe => Deals.Sum(d => d.Angebotspreis ?? d.Objekt?.Kaufpreis ?? 0);
}

public sealed class DealsVm
{
    public List<DealSpalte> Spalten { get; init; } = [];
    public int Verloren { get; init; }
    public decimal Pipeline { get; init; }
    public decimal Gewonnen { get; init; }
    public int Offen { get; init; }
}

public sealed class DealForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Bitte einen Kontakt wählen.")] public int? KontaktId { get; set; }
    public string? KontaktName { get; set; }
    public int? ObjektId { get; set; }
    [Required] public int DealphaseId { get; set; }
    public decimal? Angebotspreis { get; set; }
    public int? AbsagegrundId { get; set; }
    [StringLength(100)] public string? Zustaendig { get; set; }
    public string? Notiz { get; set; }
    public string? ReturnUrl { get; set; }

    public List<Dealphase> Phasen { get; set; } = [];
    public List<Absagegrund> Absagegruende { get; set; } = [];
    public List<(int Id, string Name)> Objekte { get; set; } = [];
}

// ---------- Aufgaben
public sealed class AufgabenVm
{
    public string Filter { get; init; } = "meine";
    public List<(string Gruppe, List<Aktivitaet> Aufgaben)> Gruppen { get; init; } = [];
    public int Meine { get; init; }
    public int Alle { get; init; }
    public List<Aktivitaetskategorie> Kategorien { get; init; } = [];
}

// ---------- Matching
public sealed class MatchingVm
{
    public string? Q { get; init; }
    public List<(Suchprofil Profil, int Treffer, int Bester)> Profile { get; init; } = [];
    public Suchprofil? Auswahl { get; init; }
    public List<MatchErgebnis> Ergebnisse { get; init; } = [];
    public int ProfileGesamt { get; init; }
}

// ---------- Aktivitäten nach Tagen
public sealed class ChronikVm
{
    public string Art { get; init; } = "";
    public string? Person { get; init; }
    public string Zeitraum { get; init; } = "";
    public DateOnly? Von { get; init; }
    public DateOnly? Bis { get; init; }
    public string? Q { get; init; }
    public int Seite { get; init; }
    public bool Mehr { get; init; }
    public DateOnly Heute { get; init; }
    public List<ChronikZeile> Zeilen { get; init; } = [];
    public List<string> Personen { get; init; } = [];
    public bool Gefiltert => Art != "" || Person is not null || Von is not null || Bis is not null || Q is not null;

    /// <summary>Dieselbe Ansicht mit einer Änderung. Ein neuer Filter beginnt wieder auf Seite 1.</summary>
    public string Link(string? art = null, string? person = null, string? zeitraum = null, int seite = 1)
    {
        var q = new List<string>();
        void Dazu(string name, string? wert) { if (!string.IsNullOrEmpty(wert)) q.Add(name + "=" + Uri.EscapeDataString(wert)); }
        Dazu("art", art ?? Art);
        Dazu("person", person ?? Person);
        Dazu("zeitraum", zeitraum ?? Zeitraum);
        if (zeitraum is null && Zeitraum == "") { Dazu("von", Von?.ToString("yyyy-MM-dd")); Dazu("bis", Bis?.ToString("yyyy-MM-dd")); }
        Dazu("q", Q);
        if (seite > 1) q.Add("seite=" + seite);
        return "/aktivitaeten" + (q.Count > 0 ? "?" + string.Join('&', q) : "");
    }
}

public sealed class ChronikEintragVm
{
    public required ChronikZeile Z { get; init; }
    public required string ReturnUrl { get; init; }
    public Aktivitaet? Aktivitaet { get; set; }
    public string? Telefon { get; set; }
    public bool DarfAendern { get; set; }
    public List<ChronikZeile> Zuletzt { get; set; } = [];
    public Protokoll? Protokoll { get; set; }
    public Protokoll? Angelegt { get; set; }
    public Protokoll? Geloescht { get; set; }
    public List<Baudorf.Crm.Data.Feldwechsel> Felder { get; set; } = [];
    public string? Link { get; set; }
}

public sealed class NotizForm
{
    public const string KategorieTelefonat = "Telefonat";
    public int? Id { get; set; }
    public bool Telefonat { get; set; }
    public string? Text { get; set; }
    public int? KontaktId { get; set; }
    public string? KontaktName { get; set; }
    public int? ObjektId { get; set; }
    public string? ObjektName { get; set; }
    public bool MitAufgabe { get; set; }
    public string? Aufgabe { get; set; }
    public DateOnly? AufgabeAm { get; set; }
    public string? ReturnUrl { get; set; }
}
