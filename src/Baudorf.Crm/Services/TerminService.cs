using System.Security.Claims;
using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

/// <summary>Geprüfte Eingabe. Fehler tragen den Namen des Felds im Formular und einen fertigen Text.</summary>
public sealed class TerminPlan
{
    public Aktivitaet? Vorhanden { get; init; }
    /// <summary>Der zu ändernde Eintrag ist inzwischen gelöscht.</summary>
    public bool Fehlt { get; init; }
    public List<(string Feld, string Text)> Fehler { get; } = [];
    public string Titel { get; set; } = "";
    public Aktivitaetskategorie? Kategorie { get; set; }
    public HashSet<int> Minuten { get; set; } = [];
    public List<DateOnly> Tage { get; } = [];
}

/// <summary>Termine und Aufgaben prüfen, speichern, verschieben: dieselben Regeln für die CRM-Seiten und die App.</summary>
public class TerminService(CrmDbContext db)
{
    private const int MaxSerie = 105;   // zwei Jahre wöchentlich

    /// <summary>Ohne eigenen Titel: "Besichtigung: Musterstraße 1" oder nur die Kategorie.</summary>
    public static string AutoTitel(Aktivitaetskategorie kategorie, Objekt? objekt, Kontakt? kontakt) =>
        kategorie.Name + ((objekt?.Anzeigename ?? kontakt?.Anzeigename) is { } bezug ? ": " + bezug : "");

    public async Task<TerminPlan> PruefenAsync(TerminForm f)
    {
        var a = f.Id is { } id ? await db.Aktivitaeten.Include(x => x.Erinnerungen).FirstOrDefaultAsync(x => x.Id == id && x.Typ != AktivitaetTypen.Notiz) : null;
        var plan = new TerminPlan { Vorhanden = a, Fehlt = f.Id is not null && a is null };
        if (plan.Fehlt) return plan;
        f.Typ = a?.Typ ?? (f.Typ == AktivitaetTypen.Aufgabe ? AktivitaetTypen.Aufgabe : AktivitaetTypen.Termin);
        var termin = f.Typ == AktivitaetTypen.Termin;

        plan.Kategorie = f.KategorieId is { } kid ? await db.Aktivitaetskategorien.FindAsync(kid) : null;
        var kontakt = f.KontaktId is { } k ? await db.Kontakte.AsNoTracking().Include(x => x.Firma).FirstOrDefaultAsync(x => x.Id == k) : null;
        var objekt = f.ObjektId is { } o ? await db.Objekte.AsNoTracking().FirstOrDefaultAsync(x => x.Id == o) : null;
        if (f.DealId is { } deal && !await db.Deals.AnyAsync(x => x.Id == deal)) f.DealId = null;

        void Falsch(string feld, string text) => plan.Fehler.Add((feld, Sprache.T(text)));
        if (f.Datum is null && termin) Falsch(nameof(f.Datum), "Bitte ein Datum wählen.");
        if (f.Datum is { Year: < 2000 or > 2100 }) Falsch(nameof(f.Datum), "Bitte das Datum prüfen.");
        if (f.Datum is null && f.Von is not null && !termin) Falsch(nameof(f.Datum), "Zur Uhrzeit fehlt das Datum.");
        if (!termin) f.Bis = null;
        if (f.Bis is not null && f.Von is null) Falsch(nameof(f.Von), "Zum Ende fehlt der Beginn.");
        else if (f.Bis <= f.Von) Falsch(nameof(f.Bis), "Das Ende muss nach dem Beginn liegen.");
        if (kontakt is null && (f.KontaktId is not null || !string.IsNullOrWhiteSpace(f.KontaktName))) Falsch(nameof(f.KontaktId), "Bitte den Kontakt aus der Liste wählen.");
        if (objekt is null && (f.ObjektId is not null || !string.IsNullOrWhiteSpace(f.ObjektName))) Falsch(nameof(f.ObjektId), "Bitte das Objekt aus der Liste wählen.");

        var titel = Leer(f.Titel);
        if (titel is null && termin && plan.Kategorie is not null) titel = AutoTitel(plan.Kategorie, objekt, kontakt);
        if (titel is null) Falsch(nameof(f.Titel), "Bitte einen Titel eingeben.");
        plan.Titel = Kurz(titel, 300) ?? "";

        plan.Minuten = f.Erinnerungen.ToHashSet();
        if (f.EigeneZahl is { } zahl)
        {
            var gesamt = zahl * (long)(f.EigeneEinheit is 1 or 60 ? f.EigeneEinheit : 1440);
            if (gesamt is < 0 or > KalenderService.MaxMinuten) Falsch(nameof(f.EigeneZahl), "Eine Erinnerung ist höchstens 90 Tage vorher möglich.");
            else plan.Minuten.Add((int)gesamt);
        }
        if (plan.Minuten.Count > 0 && f.Datum is null) Falsch(nameof(f.Erinnerungen), "Für eine Erinnerung fehlt das Datum.");

        if (f.Datum is not { Year: >= 2000 and <= 2100 } start) return plan;
        plan.Tage.Add(start);
        if (a is not null || Leer(f.Wiederholung) is not { } art) return plan;
        Func<int, DateOnly>? schritt = art switch
        {
            "woche" => i => start.AddDays(7 * i), "woche2" => i => start.AddDays(14 * i),
            "monat" => start.AddMonths, "jahr" => start.AddYears, _ => null
        };
        if (schritt is null) Falsch(nameof(f.Wiederholung), "Bitte die Wiederholung wählen.");
        else if (f.WiederholungBis is not { } ende || ende <= start) Falsch(nameof(f.WiederholungBis), "Bitte angeben, bis wann wiederholt wird.");
        else if (ende > start.AddYears(art == "jahr" ? 10 : 2)) Falsch(nameof(f.WiederholungBis), art == "jahr" ? "Jährliche Termine sind höchstens 10 Jahre im Voraus möglich." : "Wiederholungen sind höchstens 2 Jahre im Voraus möglich.");
        else for (var i = 1; i < MaxSerie && schritt(i) <= ende; i++) plan.Tage.Add(schritt(i));
        return plan;
    }

    /// <summary>Fehlerfreien Plan speichern. Liefert den (ersten) Eintrag, eine Serie legt je Tag einen eigenen an.</summary>
    public async Task<Aktivitaet> SpeichernAsync(TerminPlan plan, TerminForm f, string ich)
    {
        if (plan.Fehlt || plan.Fehler.Count > 0) throw new InvalidOperationException("Der Termin ist nicht geprüft.");
        Guid? serie = plan.Tage.Count > 1 ? Guid.NewGuid() : null;
        Aktivitaet? erster = null;
        foreach (var tag in plan.Tage.Count > 0 ? plan.Tage.Select(t => (DateOnly?)t) : [null])
        {
            var ziel = plan.Vorhanden ?? new Aktivitaet { Typ = f.Typ, ErstelltVon = ich, ErstelltAm = Zeit.Jetzt, SerieId = serie };
            ziel.Titel = plan.Titel;
            ziel.KategorieId = plan.Kategorie?.Id;
            ziel.Beschreibung = Leer(f.Beschreibung);
            ziel.KontaktId = f.KontaktId;
            ziel.ObjektId = f.ObjektId;
            ziel.DealId = f.DealId;
            ziel.Ort = Kurz(Leer(f.Ort), 200);
            ziel.Zustaendig = Kurz(Leer(f.Zustaendig), 100);
            var beginn = tag?.ToDateTime(f.Von ?? default);
            if (f.Typ == AktivitaetTypen.Termin) (ziel.Beginn, ziel.Ende) = (beginn, f.Bis is { } b ? tag!.Value.ToDateTime(b) : null);
            else ziel.FaelligAm = beginn;
            KalenderService.Erinnern(ziel, plan.Minuten);
            if (plan.Vorhanden is null) db.Aktivitaeten.Add(ziel);
            erster ??= ziel;
        }
        await db.SaveChangesAsync();
        return erster!;
    }

    /// <summary>Ohne Uhrzeit wird der Eintrag ganztägig, die Dauer bleibt sonst erhalten. Erinnerungen müssen geladen sein.</summary>
    public static void Verschieben(Aktivitaet a, DateOnly datum, TimeOnly? zeit)
    {
        var neu = datum.ToDateTime(zeit ?? default);
        if (a.Typ == AktivitaetTypen.Termin)
        {
            a.Ende = zeit is not null && a.Ende is { } ende && a.Beginn is { } beginn && ende > beginn ? neu + (ende - beginn) : null;
            a.Beginn = neu;
        }
        else a.FaelligAm = neu;
        KalenderService.Erinnern(a);
    }

    public static bool DarfLoeschen(Aktivitaet a, ClaimsPrincipal user) => a.ErstelltVon == user.Anzeigename() || user.IsInRole(CrmRollen.Admin);

    /// <summary>Spätere Einträge derselben Serie, ohne den Eintrag selbst.</summary>
    public IQueryable<Aktivitaet> Folgende(Aktivitaet a)
    {
        var (serie, zeit, id) = (a.SerieId, KalenderService.Zeitpunkt(a), a.Id);
        return db.Aktivitaeten.Where(x => serie != null && x.SerieId == serie && x.Id != id && (x.Beginn ?? x.FaelligAm) > zeit);
    }

    public async Task LoeschenAsync(Aktivitaet a, bool folgende)
    {
        if (folgende && a.SerieId is not null) db.Aktivitaeten.RemoveRange(await Folgende(a).ToListAsync());
        db.Aktivitaeten.Remove(a);
        await db.SaveChangesAsync();
    }

    private static string? Leer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Kurz(string? s, int max) => s is { } t && t.Length > max ? t[..max] : s;
}
