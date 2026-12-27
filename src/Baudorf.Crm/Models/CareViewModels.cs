using System.ComponentModel.DataAnnotations;
using Baudorf.PropertyCare.Data;

namespace Baudorf.Crm.Models;

// ---------- Arbeitsbereich Property Care

public sealed record CareBesuch(int Id, int ObjektId, string Objekt, string Adresse, DateTime Am, string Durch,
    string[] Aufgaben, string? Wunsch, string? Kunde, string? Bild, int? BerichtId);

public sealed record CareBerichtZeile(int Id, int Nummer, int ObjektId, string Objekt, string Ort, DateTime Beginn, bool Veroeffentlicht,
    int Geprueft, int Punkte, int Fotos, int? FotoId, int Hinweise, int Freigegeben);

public sealed class CareHeuteVm
{
    public DateTime Heute { get; init; }
    public List<CareBesuch> Besuche { get; init; } = [];
    public List<CareBesuch> Demnaechst { get; init; } = [];
    public List<CareBerichtZeile> Entwuerfe { get; init; } = [];
    public int Objekte { get; init; }
}

public sealed class CareBerichteVm
{
    public List<CareBerichtZeile> Zeilen { get; init; } = [];
    public List<(int Id, string Name)> Objekte { get; init; } = [];
    public int? Objekt { get; init; }
    public string? Status { get; init; }
}

/// <summary>Ein Zähler im Editor: aktueller Wert, letzter Stand und üblicher Verbrauch zwischen zwei Besuchen.</summary>
public sealed record CareZaehler(string Art, string Einheit, decimal? Wert, decimal? Zuletzt, decimal? Ueblich);

/// <summary>Hinweis für das Skript im Editor (als JSON im data-Attribut).</summary>
public sealed record CareHinweisDaten(Guid ClientId, string Titel, string Text, bool Empfehlung, string? Betrag, string? Von, string? Pdf, int? PunktId);

public sealed record CareEmpfaenger(int Id, string Name, string Email);

public sealed class CareEditorVm
{
    public Bericht Bericht { get; init; } = null!;
    public string ObjektName { get; init; } = "";
    public DateTime Beginn { get; init; }
    public DateTime? Ende { get; init; }
    public string? Wunsch { get; init; }
    public string? WunschVon { get; init; }
    public List<string> Raeume { get; init; } = [];
    public List<CareZaehler> Zaehler { get; init; } = [];
    public List<CareHinweisDaten> Hinweise { get; init; } = [];
    public List<CareEmpfaenger> Empfaenger { get; init; } = [];
    public CareVorschauVm Vorschau { get; init; } = null!;
}

/// <summary>So sieht es der Kunde. Dazu, was vor dem Veröffentlichen noch fehlt.</summary>
public sealed class CareVorschauVm
{
    public Bericht Bericht { get; init; } = null!;
    public string ObjektName { get; init; } = "";
    public DateTime Beginn { get; init; }
    public DateTime? Ende { get; init; }
    public bool MitHinweis { get; init; }
    public List<Hinweis> Hinweise { get; init; } = [];
    /// <summary>Muss vor dem Veröffentlichen erledigt sein.</summary>
    public List<string> Fehlt { get; init; } = [];
    /// <summary>Darf so bleiben, sollte aber bewusst sein.</summary>
    public List<string> Offen { get; init; } = [];
}

public sealed class CareFertigVm
{
    public Bericht Bericht { get; init; } = null!;
    public CareVorschauVm Vorschau { get; init; } = null!;
    public string KundenUrl { get; init; } = "";
    public CareBesuch? Naechster { get; init; }
    public bool Neu { get; init; }
}

public sealed record CareObjektZeile(int Id, string Name, string Adresse, string Ort, string? Bild, bool Aktiv, DateTime? NaechsterBesuch, DateTime? LetzterBericht, int Zugaenge);

public sealed class CareObjektVm
{
    public Objekt Objekt { get; init; } = null!;
    public List<Besuch> Besuche { get; init; } = [];
    public List<CareBerichtZeile> Berichte { get; init; } = [];
    public int Dokumente { get; init; }
    public int Schluessel { get; init; }
    public int Wartungen { get; init; }
}

public sealed class CareObjektForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Bitte eine Bezeichnung angeben."), StringLength(120)] public string Bezeichnung { get; set; } = "";
    [Required(ErrorMessage = "Bitte die Adresse angeben."), StringLength(200)] public string Adresse { get; set; } = "";
    [Required(ErrorMessage = "Bitte den Ort angeben."), StringLength(120)] public string Ort { get; set; } = "";
    [StringLength(40)] public string Leistung { get; set; } = "";
    public Mandat Mandat { get; set; }
    [StringLength(120)] public string? Kontrollrhythmus { get; set; }
    public bool Aktiv { get; set; } = true;
}

public sealed record CareHinweisZeile(int Id, string Titel, string Text, bool Empfehlung, HinweisStatus Status, string Objekt,
    DateTime ErstelltAm, decimal? Betrag, string? Antwort, string? AntwortVon, DateTime? AntwortAm, int? BerichtId);

public sealed class CareHinweiseVm
{
    public string Filter { get; init; } = "offen";
    public int Offen { get; init; }
    public int Beantwortet { get; init; }
    public List<CareHinweisZeile> Zeilen { get; init; } = [];
}

public sealed class CareBannerForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Bitte einen kurzen Namen angeben."), StringLength(24, ErrorMessage = "Der Name darf höchstens 24 Zeichen haben.")] public string ReiterDe { get; set; } = "";
    [StringLength(24, ErrorMessage = "Der englische Name darf höchstens 24 Zeichen haben.")] public string? ReiterEn { get; set; }
    [Required(ErrorMessage = "Bitte die kleine Zeile über dem Titel ausfüllen."), StringLength(80)] public string OberzeileDe { get; set; } = "";
    [StringLength(80)] public string? OberzeileEn { get; set; }
    [Required(ErrorMessage = "Bitte einen Titel angeben."), StringLength(80, ErrorMessage = "Der Titel darf höchstens 80 Zeichen haben.")] public string TitelDe { get; set; } = "";
    [StringLength(80, ErrorMessage = "Der englische Titel darf höchstens 80 Zeichen haben.")] public string? TitelEn { get; set; }
    [Required(ErrorMessage = "Bitte einen Text angeben."), StringLength(220, ErrorMessage = "Der Text darf höchstens 220 Zeichen haben.")] public string TextDe { get; set; } = "";
    [StringLength(220, ErrorMessage = "Der englische Text darf höchstens 220 Zeichen haben.")] public string? TextEn { get; set; }
    [StringLength(40)] public string? KnopfDe { get; set; }
    [StringLength(40)] public string? KnopfEn { get; set; }
    [StringLength(50)] public string? KnopfZusatzDe { get; set; }
    [StringLength(50)] public string? KnopfZusatzEn { get; set; }
    [StringLength(100)] public string? KnopfZiel { get; set; }
    [Range(0, 100)] public int FokusX { get; set; } = 50;
    [Range(0, 100)] public int FokusY { get; set; } = 50;
    public bool Aktiv { get; set; }
    // Nur Anzeige
    public string? BildUrl { get; set; }
    public bool EigenesBild { get; set; }
    public bool HatStandard { get; set; }
    public List<(string Pfad, string Name)> Ziele { get; set; } = [];
}
