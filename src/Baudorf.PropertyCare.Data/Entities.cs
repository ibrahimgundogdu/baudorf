using System.ComponentModel.DataAnnotations;

namespace Baudorf.PropertyCare.Data;

// ---------------------------------------------------------------------------
// Anfragen (öffentliches Formular). Datenminimierung: keine IP-Adresse gespeichert.
// ---------------------------------------------------------------------------

public enum AnfrageStatus { Neu = 0, InBearbeitung = 1, Erledigt = 2 }

public class Anfrage
{
    public int Id { get; set; }
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(200)] public string Email { get; set; } = "";
    [MaxLength(60)] public string Telefon { get; set; } = "";
    [MaxLength(120)] public string? Ort { get; set; }
    /// <summary>Schlüssel aus Inhalte.Anliegen der Website.</summary>
    [MaxLength(40)] public string Anliegen { get; set; } = "";
    [MaxLength(4000)] public string Nachricht { get; set; } = "";
    [MaxLength(5)] public string Sprache { get; set; } = "de";
    public DateTime DatenschutzAkzeptiertAm { get; set; }
    public AnfrageStatus Status { get; set; } = AnfrageStatus.Neu;
    [MaxLength(2000)] public string? Notiz { get; set; }
}

// ---------------------------------------------------------------------------
// Kundenbereich. Ein Objekt gehört einem Mandat; berechtigte Personen werden
// per E-Mail angelegt und beim ersten Login über Baudorf ID (sub) verknüpft.
// ---------------------------------------------------------------------------

public enum Mandat { Einzelauftrag = 0, Presence = 1, Signature = 2, PrivateOffice = 3 }

public class Objekt
{
    public int Id { get; set; }
    [MaxLength(120)] public string Bezeichnung { get; set; } = "";   // z. B. "Einfamilienhaus"
    [MaxLength(200)] public string Adresse { get; set; } = "";
    [MaxLength(120)] public string Ort { get; set; } = "";           // z. B. "Essen-Bredeney"
    /// <summary>Leistungs-Slug aus Inhalte.Leistungen der Website.</summary>
    [MaxLength(40)] public string Leistung { get; set; } = "";
    public Mandat Mandat { get; set; }
    [MaxLength(300)] public string? TitelbildPfad { get; set; }
    /// <summary>Vereinbarter Kontrollrhythmus, z. B. "wöchentlich, dienstags".</summary>
    [MaxLength(120)] public string? Kontrollrhythmus { get; set; }
    public bool Aktiv { get; set; } = true;
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;

    public List<ObjektZugang> Zugaenge { get; set; } = [];
    public List<Bericht> Berichte { get; set; } = [];
    public List<Hinweis> Hinweise { get; set; } = [];
    public List<Dokument> Dokumente { get; set; } = [];
    public List<Besuch> Besuche { get; set; } = [];
    public List<SchluesselEintrag> Schluessel { get; set; } = [];
    public List<SchluesselSatz> SchluesselSaetze { get; set; } = [];
    public List<Anlage> Anlagen { get; set; } = [];
    public List<WartungsTermin> Wartungen { get; set; } = [];
}

public enum ZugangsRolle { Eigentuemer = 0, Berechtigter = 1 }

public class ObjektZugang
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    [MaxLength(200)] public string Email { get; set; } = "";   // immer klein geschrieben
    [MaxLength(120)] public string? Name { get; set; }
    /// <summary>"sub" aus Baudorf ID, wird beim ersten Login gesetzt.</summary>
    [MaxLength(100)] public string? Sub { get; set; }
    public ZugangsRolle Rolle { get; set; }
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
}

public enum BerichtStatus { InOrdnung = 0, MitHinweis = 1 }

public class Bericht
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    public int Nummer { get; set; }
    public DateTime Beginn { get; set; }
    public DateTime Ende { get; set; }
    [MaxLength(120)] public string DurchgefuehrtVon { get; set; } = "";
    [MaxLength(120)] public string? Witterung { get; set; }
    public decimal? InnenTemperatur { get; set; }
    public int? Luftfeuchte { get; set; }
    public BerichtStatus Status { get; set; }
    [MaxLength(2000)] public string? Zusammenfassung { get; set; }
    public bool Veroeffentlicht { get; set; }
    public DateTime? VeroeffentlichtAm { get; set; }
    /// <summary>Geplanter Besuch, aus dem der Bericht entstanden ist (höchstens ein Bericht pro Besuch).</summary>
    public int? BesuchId { get; set; }
    public Besuch? Besuch { get; set; }

    public List<BerichtAufgabe> Aufgaben { get; set; } = [];
    public List<BerichtFoto> Fotos { get; set; } = [];
    public List<PruefPunkt> PruefPunkte { get; set; } = [];
    public List<Zaehlerstand> Zaehlerstaende { get; set; } = [];
}

/// <summary>Abhakbare Aufgabe des Besuchs (intern, erscheint nicht im Kundenbereich).</summary>
public class BerichtAufgabe
{
    public int Id { get; set; }
    public int BerichtId { get; set; }
    public Bericht Bericht { get; set; } = null!;
    [MaxLength(300)] public string Text { get; set; } = "";
    public bool Erledigt { get; set; }
    public int Reihenfolge { get; set; }
}

public class BerichtFoto
{
    public int Id { get; set; }
    public int BerichtId { get; set; }
    public Bericht Bericht { get; set; } = null!;
    /// <summary>Relativer Pfad im geschützten Speicher (nicht wwwroot).</summary>
    [MaxLength(300)] public string Pfad { get; set; } = "";
    [MaxLength(120)] public string Raum { get; set; } = "";
    public DateTime AufgenommenAm { get; set; }
    public int Reihenfolge { get; set; }
    /// <summary>Vom Gerät vergeben: ein wiederholter Upload (Funkloch) legt kein zweites Foto an.</summary>
    public Guid? ClientId { get; set; }
    /// <summary>Foto zu einem auffälligen Prüfpunkt.</summary>
    public int? PruefPunktId { get; set; }
    /// <summary>Kurzes Video ohne Ton (MP4). <see cref="VorschauPfad"/> ist dann das Standbild.</summary>
    public bool Video { get; set; }
    /// <summary>Länge des Videos in Sekunden.</summary>
    public int? Dauer { get; set; }
    [MaxLength(300)] public string? VorschauPfad { get; set; }

    public const int MaxDauer = 60;
    public string DauerText => $"{Dauer / 60}:{Dauer % 60:00}";
}

public class PruefPunkt
{
    public int Id { get; set; }
    public int BerichtId { get; set; }
    public Bericht Bericht { get; set; } = null!;
    [MaxLength(60)] public string Gruppe { get; set; } = "";      // Haustechnik, Gebäude, Außen & Post
    [MaxLength(120)] public string Bezeichnung { get; set; } = "";
    [MaxLength(120)] public string Ergebnis { get; set; } = "";
    public bool Ok { get; set; } = true;
    /// <summary>false: noch offen. Offene Punkte sieht der Kunde nie.</summary>
    public bool Geprueft { get; set; } = true;
    public int Reihenfolge { get; set; }
}

public class Zaehlerstand
{
    public int Id { get; set; }
    public int BerichtId { get; set; }
    public Bericht Bericht { get; set; } = null!;
    [MaxLength(40)] public string Art { get; set; } = "";         // Strom, Wasser, Gas
    public decimal Wert { get; set; }
    [MaxLength(10)] public string Einheit { get; set; } = "";
    public decimal? Veraenderung { get; set; }
}

public enum HinweisArt { Beobachtung = 0, Empfehlung = 1 }
public enum HinweisStatus { Offen = 0, Freigegeben = 1, Rueckfrage = 2, Erledigt = 3, Abgelehnt = 4 }

public class Hinweis
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    public int? BerichtId { get; set; }
    [MaxLength(160)] public string Titel { get; set; } = "";
    [MaxLength(2000)] public string Text { get; set; } = "";
    public HinweisArt Art { get; set; }
    public decimal? AngebotBetrag { get; set; }
    [MaxLength(160)] public string? AngebotVon { get; set; }
    public DateTime? AngebotAm { get; set; }
    /// <summary>Angebot als PDF in den Dokumenten (optional).</summary>
    public int? AngebotDokumentId { get; set; }
    [MaxLength(120)] public string? ErstelltVon { get; set; }
    public HinweisStatus Status { get; set; }
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
    public DateTime? EntschiedenAm { get; set; }
    [MaxLength(120)] public string? EntschiedenVon { get; set; }
    [MaxLength(2000)] public string? Rueckfrage { get; set; }
    /// <summary>false: gehört zu einem Berichtsentwurf und ist im Kundenbereich noch nicht sichtbar.</summary>
    public bool Veroeffentlicht { get; set; } = true;
    public int? PruefPunktId { get; set; }
    /// <summary>Vom Gerät vergeben, siehe <see cref="BerichtFoto.ClientId"/>.</summary>
    public Guid? ClientId { get; set; }
}

public static class DokumentKategorien
{
    public const string Angebote = "Angebote";
    public const string Wartungsnachweise = "Wartungsnachweise";
    /// <summary>Vom Kunden hochgeladen.</summary>
    public const string VonIhnen = "Von Ihnen";

    /// <summary>Reihenfolge im Kundenbereich. Der Wert steht in der Datenbank, deshalb nicht umbenennen.</summary>
    public static readonly string[] Alle =
        ["Verträge und Vollmachten", "Protokolle", Wartungsnachweise, Angebote, "Schlüsselprotokolle", VonIhnen];
}

public class Dokument
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    [MaxLength(160)] public string Titel { get; set; } = "";
    [MaxLength(60)] public string Kategorie { get; set; } = "";   // Grundrisse, Energieausweis, Wartung, Versicherung
    [MaxLength(300)] public string Pfad { get; set; } = "";
    [MaxLength(100)] public string ContentType { get; set; } = "application/pdf";
    public long Groesse { get; set; }
    /// <summary>false: Angebot zu einem Hinweis im Entwurf, im Kundenbereich noch nicht sichtbar.</summary>
    public bool Veroeffentlicht { get; set; } = true;
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
}

public class Besuch
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    public DateTime GeplantAm { get; set; }
    [MaxLength(120)] public string Durch { get; set; } = "";
    /// <summary>Aufgaben, eine pro Zeile.</summary>
    [MaxLength(2000)] public string Aufgaben { get; set; } = "";
    [MaxLength(2000)] public string? KundenWunsch { get; set; }
}

public class SchluesselEintrag
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    public DateTime Zeitpunkt { get; set; }
    [MaxLength(300)] public string Text { get; set; } = "";
    [MaxLength(120)] public string? Person { get; set; }
    [MaxLength(160)] public string? Anlass { get; set; }
    [MaxLength(120)] public string? SchluesselName { get; set; }
}

// ---------------------------------------------------------------------------
// Schlüssel-Bestand: wo welcher Schlüssel gerade ist.
// ---------------------------------------------------------------------------

public enum SchluesselStatus { Verwahrt = 0, Ausgegeben = 1, BeimEigentuemer = 2 }

public class SchluesselSatz
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    [MaxLength(120)] public string Bezeichnung { get; set; } = "";   // Haustür, Garage
    [MaxLength(60)] public string Anzahl { get; set; } = "";         // "2 Schlüssel"
    public SchluesselStatus Status { get; set; }
    /// <summary>Ort bzw. bei Ausgabe: an wen und bis wann.</summary>
    [MaxLength(200)] public string Ort { get; set; } = "";
    /// <summary>Nur bei Ausgabe: vereinbarter Tag der Rückgabe.</summary>
    public DateOnly? RueckgabeBis { get; set; }
    /// <summary>Für diesen Rückgabetag ging die Erinnerung schon hinaus. Ein neuer Tag löst wieder eine aus.</summary>
    public DateOnly? ErinnertFuer { get; set; }
    public int Reihenfolge { get; set; }
}

// ---------------------------------------------------------------------------
// Wartung: Anlagen mit Intervall und einzelne Termine (Fachbetriebe führen aus,
// BAUDORF koordiniert, öffnet und begleitet).
// ---------------------------------------------------------------------------

public enum AnlagenStatus { Planmaessig = 0, Faellig = 1, InPlanung = 2 }

public class Anlage
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    [MaxLength(120)] public string Name { get; set; } = "";
    /// <summary>Icon-Schlüssel: heizung, wasser, rauch, haus, kamin, garten.</summary>
    [MaxLength(30)] public string Art { get; set; } = "haus";
    /// <summary>Freier Text ("Frühjahr und Herbst"), wenn kein festes Intervall in Monaten gilt.</summary>
    [MaxLength(80)] public string Intervall { get; set; } = "";
    public int? IntervallMonate { get; set; }
    /// <summary>Freier Text, gilt nur ohne das Datum darunter.</summary>
    [MaxLength(60)] public string? Zuletzt { get; set; }
    [MaxLength(60)] public string? Naechste { get; set; }
    public DateOnly? ZuletztAm { get; set; }
    public DateOnly? NaechsteAm { get; set; }
    public DateOnly? ErinnertFuer { get; set; }
    public AnlagenStatus Status { get; set; }
    public int Reihenfolge { get; set; }
}

public enum WartungsStatus { Geplant = 0, Bestaetigt = 1, InPlanung = 2, Erledigt = 3 }

public class WartungsTermin
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    [MaxLength(160)] public string Titel { get; set; } = "";
    /// <summary>Bei Status InPlanung nur Monat/Jahr relevant.</summary>
    public DateTime Datum { get; set; }
    [MaxLength(200)] public string Text { get; set; } = "";
    public WartungsStatus Status { get; set; }
    /// <summary>Anlage, zu der der Termin gehört. Beim Erledigen rückt deren nächster Termin weiter.</summary>
    public int? AnlageId { get; set; }
    public Anlage? Anlage { get; set; }
    /// <summary>Wartungsnachweis oder Rechnung in den Dokumenten.</summary>
    public int? DokumentId { get; set; }
    public Dokument? Dokument { get; set; }
    /// <summary>Intern (Fachbetrieb, Telefon, Kosten). Sieht der Kunde nie.</summary>
    [MaxLength(1000)] public string? Notiz { get; set; }
    public DateOnly? ErinnertFuer { get; set; }
}

// ---------------------------------------------------------------------------
// Zugang zum Kundenbereich: keine offene Registrierung. BAUDORF lädt berechtigte
// Personen per E-Mail ein (Link 7 Tage gültig, nur für die eingeladene Adresse).
// Wer keine Einladung hat, stellt eine Zugangsanfrage; Andrea prüft telefonisch
// und gibt frei oder lehnt ab. Jede Aktion landet im Zugangsprotokoll.
// ---------------------------------------------------------------------------

public class Einladung
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public Objekt Objekt { get; set; } = null!;
    [MaxLength(200)] public string Email { get; set; } = "";   // immer klein geschrieben
    [MaxLength(120)] public string? Name { get; set; }
    public ZugangsRolle Rolle { get; set; } = ZugangsRolle.Berechtigter;
    [MaxLength(5)] public string Sprache { get; set; } = "de";
    /// <summary>SHA-256 des Tokens aus dem Link (Base64url). Das Token selbst wird nie gespeichert.</summary>
    [MaxLength(64)] public string TokenHash { get; set; } = "";
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
    public DateTime GueltigBis { get; set; }
    [MaxLength(200)] public string ErstelltVon { get; set; } = "";
    public DateTime? AngenommenAm { get; set; }
    public DateTime? ZurueckgezogenAm { get; set; }
    public int? ZugangsanfrageId { get; set; }

    public bool Offen(DateTime jetzt) => AngenommenAm is null && ZurueckgezogenAm is null && GueltigBis > jetzt;
}

public enum Beziehung { Eigentuemer = 0, Erbe = 1, Bevollmaechtigt = 2, Angehoeriger = 3, Verwaltung = 4, Sonstiges = 5 }
public enum ZugangsanfrageStatus { Neu = 0, Freigegeben = 1, Abgelehnt = 2 }

public class Zugangsanfrage
{
    public int Id { get; set; }
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(200)] public string Email { get; set; } = "";
    [MaxLength(60)] public string Telefon { get; set; } = "";
    /// <summary>Objekt in eigenen Worten (Adresse oder Ort), noch keine Zuordnung.</summary>
    [MaxLength(200)] public string ObjektAngabe { get; set; } = "";
    public Beziehung Beziehung { get; set; }
    [MaxLength(1000)] public string? Nachricht { get; set; }
    [MaxLength(5)] public string Sprache { get; set; } = "de";
    public DateTime DatenschutzAkzeptiertAm { get; set; }
    public ZugangsanfrageStatus Status { get; set; } = ZugangsanfrageStatus.Neu;
    public DateTime? BearbeitetAm { get; set; }
    [MaxLength(200)] public string? BearbeitetVon { get; set; }
    /// <summary>Interne Notiz (z. B. Ergebnis des Rückrufs, Grund der Ablehnung). Nie an den Kunden.</summary>
    [MaxLength(1000)] public string? Notiz { get; set; }
}

public class ZugangsProtokoll
{
    public long Id { get; set; }
    public DateTime Zeitpunkt { get; set; } = DateTime.UtcNow;
    /// <summary>z. B. "einladung", "angenommen", "anfrage", "freigegeben", "abgelehnt", "entfernt", "zurueckgezogen".</summary>
    [MaxLength(30)] public string Aktion { get; set; } = "";
    [MaxLength(200)] public string Email { get; set; } = "";
    public int? ObjektId { get; set; }
    [MaxLength(200)] public string Von { get; set; } = "";
    [MaxLength(500)] public string? Details { get; set; }
}

// ---------------------------------------------------------------------------
// Startseite: Hero-Banner. Andrea pflegt Foto und Texte selbst im CRM (/care/banner),
// die Website zeigt die aktiven Banner in dieser Reihenfolge.
// ---------------------------------------------------------------------------

public class Banner
{
    public const int MaxAnzahl = 4;
    /// <summary>Bildgrößen im Speicher; die größte Datei kann schmaler sein (siehe BildBreite).</summary>
    public static readonly int[] Groessen = [800, 1280, 2000];
    public static string BildPfad(Guid bild, int groesse) => $"banner/{bild:N}/{groesse}.jpg";

    public int Id { get; set; }
    public int Reihenfolge { get; set; }
    public bool Aktiv { get; set; }
    /// <summary>Kurzer Name im Umschalter, z. B. "Wohnen".</summary>
    [MaxLength(24)] public string ReiterDe { get; set; } = "";
    [MaxLength(24)] public string? ReiterEn { get; set; }
    [MaxLength(80)] public string OberzeileDe { get; set; } = "";
    [MaxLength(80)] public string? OberzeileEn { get; set; }
    /// <summary>Höchstens zwei Zeilen; das letzte Wort erscheint in Gold.</summary>
    [MaxLength(80)] public string TitelDe { get; set; } = "";
    [MaxLength(80)] public string? TitelEn { get; set; }
    [MaxLength(220)] public string TextDe { get; set; } = "";
    [MaxLength(220)] public string? TextEn { get; set; }
    /// <summary>Zweiter Knopf neben "Erstgespräch vereinbaren"; ohne Ziel wird er nicht gezeigt.</summary>
    [MaxLength(40)] public string? KnopfDe { get; set; }
    [MaxLength(40)] public string? KnopfEn { get; set; }
    [MaxLength(50)] public string? KnopfZusatzDe { get; set; }
    [MaxLength(50)] public string? KnopfZusatzEn { get; set; }
    [MaxLength(100)] public string? KnopfZiel { get; set; }
    /// <summary>Mitgeliefertes Bild der Website ("hero", "interior" oder "neubau", siehe Bilder.cs), solange kein eigenes Foto hochgeladen ist.</summary>
    [MaxLength(20)] public string? Standardbild { get; set; }
    /// <summary>Eigenes Foto. Jede neue Datei bekommt eine neue Id, damit Browser sie sofort neu laden.</summary>
    public Guid? BildId { get; set; }
    public int BildBreite { get; set; }
    /// <summary>Bildausschnitt in Prozent (0 = links/oben, 100 = rechts/unten).</summary>
    public int FokusX { get; set; } = 50;
    public int FokusY { get; set; } = 50;
    public DateTime GeaendertAm { get; set; } = DateTime.UtcNow;
    [MaxLength(120)] public string? GeaendertVon { get; set; }

    public bool HatBild => BildId is not null || Standardbild is not null;
}
