using System.ComponentModel.DataAnnotations;
using Baudorf.Crm.Data;

namespace Baudorf.Crm.Models;

/// <summary>Zahlen kommen als Text an ("2.000.000 €", "18,5") und werden in SuchprofilService gelesen.</summary>
public sealed class SuchprofilForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Bitte einen Kontakt wählen.")] public int? KontaktId { get; set; }
    public string? KontaktName { get; set; }
    [StringLength(200)] public string? Bezeichnung { get; set; }
    public bool Aktiv { get; set; } = true;
    public string? Vermarktungsart { get; set; }
    /// <summary>Orte, Regionen und Bundesländer, mit Komma getrennt.</summary>
    [StringLength(2000)] public string? Orte { get; set; }
    /// <summary>leer = nur der Ort, Zahl = Kilometer, "x" = eigener Wert in UmkreisKm</summary>
    public string? Umkreis { get; set; }
    public string? UmkreisKm { get; set; }
    public string? KaufpreisVon { get; set; }
    public string? KaufpreisBis { get; set; }
    public string? FlaecheVon { get; set; }
    public string? FlaecheBis { get; set; }
    public string? FaktorVon { get; set; }
    public string? FaktorBis { get; set; }
    public List<int> MerkmalIds { get; set; } = [];
    public List<int> ObjektartIds { get; set; } = [];
    [StringLength(4000)] public string? Notiz { get; set; }
    public string? ReturnUrl { get; set; }

    public List<Merkmal> Merkmale { get; set; } = [];
    public List<Objektart> Objektarten { get; set; } = [];
    public SuchprofilVorschau Vorschau { get; set; } = new();
}

public sealed record VorschauZeile(Objekt Objekt, int Score, bool Passt, string Grund);

public sealed class SuchprofilVorschau
{
    public List<VorschauZeile> Passend { get; init; } = [];
    public List<VorschauZeile> Daneben { get; init; } = [];
    /// <summary>Ein Ort und ein weiteres Kriterium (oder zwei Kriterien) sind das Mindeste für einen Vergleich.</summary>
    public bool Vergleichbar { get; init; }
    public bool Aktiv { get; init; } = true;
    public List<string> Unbekannt { get; init; } = [];
}

public sealed record SuchprofilZeile(Suchprofil Profil, int Treffer);

public sealed class SuchprofileVm
{
    public string Tab { get; init; } = "alle";
    public string? Q { get; init; }
    public int? Preis { get; init; }
    public int? Merkmal { get; init; }
    public int Seite { get; init; } = 1;
    public int ProSeite { get; init; } = 50;
    public int Gesamt { get; init; }
    public Dictionary<string, int> Zahlen { get; init; } = [];
    public List<SuchprofilZeile> Zeilen { get; init; } = [];
    public List<Merkmal> Merkmale { get; init; } = [];
    public int Seiten => Math.Max(1, (int)Math.Ceiling(Gesamt / (double)ProSeite));
}
