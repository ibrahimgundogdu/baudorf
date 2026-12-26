using System.ComponentModel.DataAnnotations;
using Baudorf.PropertyCare.Data;

namespace Baudorf.Crm.Models;

/// <summary>Auswahl eines Objekts in Filtern und Formularen.</summary>
public sealed record CareObjektWahl(int Id, string Name, bool Aktiv);

public sealed class CareZugaengeVm
{
    public List<Zugangsanfrage> Offen { get; init; } = [];
    public List<Zugangsanfrage> Bearbeitet { get; init; } = [];
    public List<Objekt> Objekte { get; init; } = [];
    public List<Einladung> Einladungen { get; init; } = [];
    public List<ZugangsProtokoll> Protokoll { get; init; } = [];
    public int? Objekt { get; init; }
    public Dictionary<int, string> Namen { get; init; } = [];
}

public sealed class CareDokumenteVm
{
    public List<CareObjektWahl> Objekte { get; init; } = [];
    public int? Objekt { get; init; }
    public string? Kategorie { get; init; }
    public List<Dokument> Zeilen { get; init; } = [];
}

/// <param name="Angebot">Gehört als Angebot zu einem Hinweis: Sichtbarkeit und Löschen steuert der Bericht.</param>
public sealed record CareDokumentVm(Dokument Dokument, bool Angebot);

public sealed class CareSchluesselVm
{
    public List<CareObjektWahl> Objekte { get; init; } = [];
    public int? Objekt { get; init; }
    public List<SchluesselSatz> Saetze { get; init; } = [];
    public List<SchluesselEintrag> Protokoll { get; init; } = [];
}

public sealed class CareSchluesselForm
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    [Required(ErrorMessage = "Bitte angeben, wofür der Schlüssel ist."), StringLength(120)] public string Bezeichnung { get; set; } = "";
    [Required(ErrorMessage = "Bitte die Anzahl angeben."), StringLength(60)] public string Anzahl { get; set; } = "";
    [Required(ErrorMessage = "Bitte angeben, wo der Schlüssel liegt."), StringLength(200)] public string Ort { get; set; } = "";

    public List<CareObjektWahl> Objekte { get; set; } = [];
    public SchluesselSatz? Satz { get; set; }
}

public sealed class CareWartungVm
{
    public List<CareObjektWahl> Objekte { get; init; } = [];
    public int? Objekt { get; init; }
    public List<WartungsTermin> Anstehend { get; init; } = [];
    public List<WartungsTermin> Erledigt { get; init; } = [];
    public List<Anlage> Anlagen { get; init; } = [];
}

public sealed class CareTerminForm
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    public int? AnlageId { get; set; }
    [Required(ErrorMessage = "Bitte einen Titel angeben."), StringLength(160)] public string Titel { get; set; } = "";
    public string? Datum { get; set; }
    public string? Uhrzeit { get; set; }
    public WartungsStatus Status { get; set; }
    [StringLength(200)] public string? Text { get; set; }
    [StringLength(1000)] public string? Notiz { get; set; }

    public List<CareObjektWahl> Objekte { get; set; } = [];
    public List<Anlage> Anlagen { get; set; } = [];
    public WartungsTermin? Termin { get; set; }
}

public sealed class CareAnlageForm
{
    public int Id { get; set; }
    public int ObjektId { get; set; }
    [Required(ErrorMessage = "Bitte einen Namen angeben."), StringLength(120)] public string Name { get; set; } = "";
    public string Art { get; set; } = "haus";
    public int? IntervallMonate { get; set; }
    [StringLength(80)] public string? Intervall { get; set; }
    public DateOnly? ZuletztAm { get; set; }
    public DateOnly? NaechsteAm { get; set; }
    public AnlagenStatus Status { get; set; }

    public List<CareObjektWahl> Objekte { get; set; } = [];
}
