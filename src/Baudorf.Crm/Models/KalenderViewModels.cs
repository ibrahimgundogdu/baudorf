using Baudorf.Crm.Data;
using Baudorf.Crm.Services;

namespace Baudorf.Crm.Models;

public sealed class KalenderVm
{
    public string Ansicht { get; init; } = "woche";
    public DateOnly Datum { get; init; }
    public DateOnly Heute { get; init; }
    /// <summary>Tage im Raster: Woche 7, Monat volle Wochen, Liste 30.</summary>
    public List<DateOnly> Tage { get; init; } = [];
    /// <summary>Tage der Liste. In der Wochenansicht auf dem Handy ab dem gewählten Tag.</summary>
    public List<DateOnly> ListenTage { get; init; } = [];
    public ILookup<DateOnly, KalenderEintrag> Eintraege { get; init; } = Array.Empty<KalenderEintrag>().ToLookup(e => e.Tag);
    public DateOnly Zurueck { get; init; }
    public DateOnly Weiter { get; init; }
    public string Person { get; init; } = "";
    public List<string> Personen { get; init; } = [];
    public List<Aktivitaet> Ueberfaellig { get; init; } = [];
    public int UeberfaelligGesamt { get; init; }
    public List<Aktivitaet> OhneDatum { get; init; } = [];
    public int OhneDatumGesamt { get; init; }
    public bool MitCare { get; init; }

    public string Link(string? ansicht = null, DateOnly? datum = null, string? person = null)
    {
        var p = person ?? Person;
        return $"/kalender?ansicht={ansicht ?? Ansicht}&datum={datum ?? Datum:yyyy-MM-dd}{(p == "" ? "" : "&person=" + Uri.EscapeDataString(p))}";
    }
}

public sealed record TerminVm(Aktivitaet A, string? Telefon, string ReturnUrl, bool DarfLoeschen, int Folgende);

public sealed class TerminForm
{
    public int? Id { get; set; }
    public string Typ { get; set; } = AktivitaetTypen.Termin;
    public int? KategorieId { get; set; }
    public string? Titel { get; set; }
    public DateOnly? Datum { get; set; }
    public TimeOnly? Von { get; set; }
    public TimeOnly? Bis { get; set; }
    public int? KontaktId { get; set; }
    public int? ObjektId { get; set; }
    public int? DealId { get; set; }
    public string? Ort { get; set; }
    public string? Zustaendig { get; set; }
    public string? Wiederholung { get; set; }
    public DateOnly? WiederholungBis { get; set; }
    public int[] Erinnerungen { get; set; } = [];
    public int? EigeneZahl { get; set; }
    public int EigeneEinheit { get; set; } = 1440;
    public string? Beschreibung { get; set; }
    public string? ReturnUrl { get; set; }

    // Nur für die Anzeige
    public string? KontaktName { get; set; }
    public string? ObjektName { get; set; }
    public List<Aktivitaetskategorie> Kategorien { get; set; } = [];
    public List<string> Personen { get; set; } = [];
}
