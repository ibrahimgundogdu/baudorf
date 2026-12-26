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
    public string ZugaengeUrl { get; init; } = "";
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
