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
    /// <summary>Schlüssel aus <see cref="Baudorf.PropertyCare.Services.Inhalte.Anliegen"/>.</summary>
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
    /// <summary>Leistungs-Slug aus <see cref="Baudorf.PropertyCare.Services.Inhalte.Leistungen"/>.</summary>
    [MaxLength(40)] public string Leistung { get; set; } = "";
    public Mandat Mandat { get; set; }
    [MaxLength(300)] public string? TitelbildPfad { get; set; }
    public bool Aktiv { get; set; } = true;
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;

    public List<ObjektZugang> Zugaenge { get; set; } = [];
    public List<Bericht> Berichte { get; set; } = [];
    public List<Hinweis> Hinweise { get; set; } = [];
    public List<Dokument> Dokumente { get; set; } = [];
    public List<Besuch> Besuche { get; set; } = [];
    public List<SchluesselEintrag> Schluessel { get; set; } = [];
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

    public List<BerichtFoto> Fotos { get; set; } = [];
    public List<PruefPunkt> PruefPunkte { get; set; } = [];
    public List<Zaehlerstand> Zaehlerstaende { get; set; } = [];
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
public enum HinweisStatus { Offen = 0, Freigegeben = 1, Rueckfrage = 2, Erledigt = 3 }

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
    public HinweisStatus Status { get; set; }
    public DateTime ErstelltAm { get; set; } = DateTime.UtcNow;
    public DateTime? EntschiedenAm { get; set; }
    [MaxLength(120)] public string? EntschiedenVon { get; set; }
    [MaxLength(2000)] public string? Rueckfrage { get; set; }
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
}
