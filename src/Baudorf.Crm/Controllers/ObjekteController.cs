using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Controllers;

[Route("objekte")]
public class ObjekteController(CrmDbContext db, FeedService feed, MatchingService matching, VerlaufService verlauf, ObjektFotos fotos) : CrmController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int? status, string ansicht = "galerie")
    {
        q = Leer(q);
        var basis = db.Objekte.AsNoTracking();
        if (q is not null)
        {
            var muster = "%" + q.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            basis = basis.Where(o => EF.Functions.ILike(o.Titel ?? "", muster) || EF.Functions.ILike(o.Bezeichnung ?? "", muster)
                                  || EF.Functions.ILike(o.Ort ?? "", muster) || EF.Functions.ILike(o.Strasse ?? "", muster)
                                  || EF.Functions.ILike(o.Objektnummer ?? "", muster) || EF.Functions.ILike(o.Plz ?? "", muster));
        }
        var statusListe = await db.Objektstatus.AsNoTracking().Where(s => s.Aktiv).OrderBy(s => s.Sortierung).ToListAsync();
        var zaehler = await basis.GroupBy(o => o.ObjektstatusId).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync();
        var gesamt = zaehler.Sum(z => z.Anzahl);
        if (status is not null) basis = basis.Where(o => o.ObjektstatusId == status);

        var objekte = await basis.Include(o => o.Objektstatus).Include(o => o.Objektart).Include(o => o.Merkmale)
            .Include(o => o.Deals).ThenInclude(d => d.Phase)
            .OrderBy(o => o.Objektstatus == null ? 99 : o.Objektstatus.Sortierung).ThenByDescending(o => o.ErstelltAm).ThenByDescending(o => o.Id)
            .AsSplitQuery().ToListAsync();

        // Interessenten je Objekt (Kontakte mit passendem Suchprofil)
        var treffer = (await matching.AlleAsync())
            .GroupBy(m => m.Objekt.Id).ToDictionary(g => g.Key, g => g.Select(m => m.Profil.KontaktId).Distinct().Count());

        var titelbilder = await fotos.TitelbilderAsync(objekte);

        return View(new ObjekteVm
        {
            Q = q, Status = status, Ansicht = ansicht == "tabelle" ? "tabelle" : "galerie", Gesamt = gesamt,
            StatusListe = statusListe.Select(s => (s, zaehler.FirstOrDefault(z => z.Key == s.Id)?.Anzahl ?? 0)).Where(x => x.Item2 > 0).ToList(),
            Karten = objekte.Select(o => new ObjektKarte
            {
                Objekt = o,
                Foto = titelbilder.GetValueOrDefault(o.Id),
                Interessenten = treffer.GetValueOrDefault(o.Id),
                Deals = o.Deals.Count(d => !d.Phase.IstAbschluss && !d.Phase.IstVerloren)
            }).ToList()
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var o = await db.Objekte.AsNoTracking()
            .Include(x => x.Objektart).Include(x => x.Nutzungsart).Include(x => x.Objektstatus)
            .Include(x => x.Energieausweis)
            .Include(x => x.Kontakte).ThenInclude(k => k.Kontakt)
            .Include(x => x.Merkmale).ThenInclude(m => m.Merkmal)
            .Include(x => x.Zielgruppen).ThenInclude(z => z.Rolle)
            .Include(x => x.Deals).ThenInclude(d => d.Phase)
            .Include(x => x.Deals).ThenInclude(d => d.Kontakt)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();

        return View(new ObjektVm
        {
            Objekt = o,
            Inserat = await fotos.LadenAsync(o.InseratId),
            Interessenten = await matching.FuerObjektAsync(o),
            Feed = await feed.LadenAsync(objektId: id, anzahl: 60),
            OffeneAufgaben = await db.Aktivitaeten.AsNoTracking()
                .Where(a => a.ObjektId == id && a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt)
                .OrderBy(a => a.FaelligAm == null).ThenBy(a => a.FaelligAm).ToListAsync(),
            Kategorien = await db.Aktivitaetskategorien.AsNoTracking().Where(c => c.Aktiv).OrderBy(c => c.Sortierung).ToListAsync(),
            Dateien = await db.Dateien.CountAsync(d => d.ObjektId == id)
        });
    }

    [HttpGet("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu()
    {
        var vorbereitung = await db.Objektstatus.Where(s => s.Name == "Vorbereitung").Select(s => (int?)s.Id).FirstOrDefaultAsync();
        return View("Formular", await ListenAsync(new ObjektForm { ObjektstatusId = vorbereitung, Zustaendig = Ich, Land = "Deutschland" }));
    }

    [HttpPost("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu(ObjektForm f)
    {
        if (!ModelState.IsValid) return View("Formular", await ListenAsync(f));
        var o = new Objekt { ErstelltAm = Zeit.Jetzt };
        Uebernehmen(f, o);
        db.Objekte.Add(o);
        await db.SaveChangesAsync();
        await NebendatenSpeichernAsync(o.Id, f);
        verlauf.Protokoll("Objekt", o.Id, "Objekt angelegt");
        await db.SaveChangesAsync();
        Hinweis("Objekt angelegt.");
        return Redirect($"/objekte/{o.Id}");
    }

    [HttpGet("{id:int}/bearbeiten"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var o = await db.Objekte.AsNoTracking().Include(x => x.Merkmale).Include(x => x.Energieausweis).FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();
        var f = new ObjektForm
        {
            Id = o.Id, Objektnummer = o.Objektnummer, Titel = o.Titel ?? o.Bezeichnung, Bezeichnung = o.Bezeichnung,
            ObjektartId = o.ObjektartId, NutzungsartId = o.NutzungsartId, ObjektstatusId = o.ObjektstatusId, Vermarktungsart = o.Vermarktungsart,
            Strasse = o.Strasse, Hausnummer = o.Hausnummer, Plz = o.Plz, Ort = o.Ort, Land = o.Land,
            Baujahr = o.Baujahr, ModernisiertJahr = o.ModernisiertJahr, Objektzustand = o.Objektzustand, Zimmer = o.Zimmer,
            Wohnflaeche = o.Wohnflaeche, Nutzflaeche = o.Nutzflaeche, Grundstuecksflaeche = o.Grundstuecksflaeche,
            Kaufpreis = o.Kaufpreis, PreisAufAnfrage = o.PreisAufAnfrage, JnkmIst = o.JnkmIst, JnkmSoll = o.JnkmSoll,
            Provision = o.Provision, Auftragsart = o.Auftragsart, AuftragBis = o.AuftragBis, Zustaendig = o.Zustaendig,
            Objektbeschreibung = o.Objektbeschreibung, Lagebeschreibung = o.Lagebeschreibung,
            Ausstattungsbeschreibung = o.Ausstattungsbeschreibung, InterneNotiz = o.InterneNotiz,
            Merkmale = o.Merkmale.Select(m => m.MerkmalId).ToList(),
            Effizienzklasse = o.Energieausweis?.Effizienzklasse, Energiekennwert = o.Energieausweis?.Energiekennwert,
            Energietraeger = o.Energieausweis?.Energietraeger, InseratId = o.InseratId
        };
        return View("Formular", await ListenAsync(f));
    }

    [HttpPost("{id:int}/bearbeiten"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id, ObjektForm f)
    {
        f.Id = id;
        var o = await db.Objekte.Include(x => x.Objektstatus).FirstOrDefaultAsync(x => x.Id == id);
        if (o is null) return NotFound();
        if (!ModelState.IsValid) return View("Formular", await ListenAsync(f));

        var status = await db.Objektstatus.ToDictionaryAsync(s => s.Id, s => s.Name);
        var diff = VerlaufService.Diff([
            ("Titel", o.Titel, Leer(f.Titel)), ("Objektnummer", o.Objektnummer, Leer(f.Objektnummer)),
            ("Status", o.ObjektstatusId is null ? null : status.GetValueOrDefault(o.ObjektstatusId.Value), f.ObjektstatusId is null ? null : status.GetValueOrDefault(f.ObjektstatusId.Value)),
            ("Adresse", Fmt.Adresse(o), Fmt.Adresse(new Objekt { Strasse = Leer(f.Strasse), Hausnummer = Leer(f.Hausnummer), Plz = Leer(f.Plz), Ort = Leer(f.Ort) })),
            ("Kaufpreis", o.Kaufpreis, f.Kaufpreis), ("Preis auf Anfrage", o.PreisAufAnfrage, f.PreisAufAnfrage),
            ("Jahresnettokaltmiete", o.JnkmIst, f.JnkmIst), ("Wohnfläche", o.Wohnflaeche, f.Wohnflaeche),
            ("Nutzfläche", o.Nutzflaeche, f.Nutzflaeche), ("Grundstück", o.Grundstuecksflaeche, f.Grundstuecksflaeche),
            ("Baujahr", o.Baujahr, f.Baujahr), ("Zuständig", o.Zustaendig, Leer(f.Zustaendig)), ("Provision", o.Provision, Leer(f.Provision)),
            ("Inserat-Nr. auf baudorf.de", o.InseratId, f.InseratId)
        ]);
        Uebernehmen(f, o);
        o.GeaendertAm = Zeit.Jetzt;
        await NebendatenSpeichernAsync(id, f);
        if (diff is not null) verlauf.Protokoll("Objekt", id, "Objekt bearbeitet", diff);
        await db.SaveChangesAsync();
        Hinweis("Änderungen gespeichert.");
        return Redirect($"/objekte/{id}");
    }

    /// <summary>Kontakt als Eigentümer/Ansprechpartner/Verwalter/Tippgeber verknüpfen.</summary>
    [HttpPost("{id:int}/beteiligte"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Beteiligter(int id, int? kontaktId, string rolle)
    {
        if (kontaktId is null || !ObjektRollen.Alle.Contains(rolle) || !await db.Objekte.AnyAsync(o => o.Id == id)
            || await db.Kontakte.FindAsync(kontaktId) is not { } k)
        {
            Fehler("Bitte einen Kontakt und eine Rolle wählen.");
            return Redirect($"/objekte/{id}");
        }
        if (!await db.ObjektKontakte.AnyAsync(x => x.ObjektId == id && x.KontaktId == kontaktId && x.Rolle == rolle))
        {
            db.ObjektKontakte.Add(new ObjektKontakt { ObjektId = id, KontaktId = k.Id, Rolle = rolle });
            verlauf.Protokoll("Objekt", id, $"{rolle} hinzugefügt", VerlaufService.Diff([(rolle, null, k.Anzeigename)]));
            await db.SaveChangesAsync();
        }
        return Redirect($"/objekte/{id}");
    }

    [HttpPost("{id:int}/beteiligte/entfernen"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> BeteiligterEntfernen(int id, int kontaktId, string rolle)
    {
        var x = await db.ObjektKontakte.Include(y => y.Kontakt).FirstOrDefaultAsync(y => y.ObjektId == id && y.KontaktId == kontaktId && y.Rolle == rolle);
        if (x is not null)
        {
            db.ObjektKontakte.Remove(x);
            verlauf.Protokoll("Objekt", id, $"{rolle} entfernt", VerlaufService.Diff([(rolle, x.Kontakt.Anzeigename, null)]));
            await db.SaveChangesAsync();
        }
        return Redirect($"/objekte/{id}");
    }

    private static void Uebernehmen(ObjektForm f, Objekt o)
    {
        o.Objektnummer = Leer(f.Objektnummer);
        o.Titel = Leer(f.Titel);
        o.Bezeichnung = Leer(f.Bezeichnung);
        o.ObjektartId = f.ObjektartId;
        o.NutzungsartId = f.NutzungsartId;
        o.ObjektstatusId = f.ObjektstatusId;
        o.Vermarktungsart = f.Vermarktungsart is "Kauf" or "Miete" ? f.Vermarktungsart : null;
        o.Strasse = Leer(f.Strasse);
        o.Hausnummer = Leer(f.Hausnummer);
        o.Plz = Leer(f.Plz);
        o.Ort = Leer(f.Ort);
        o.Land = Leer(f.Land);
        o.Baujahr = f.Baujahr;
        o.ModernisiertJahr = f.ModernisiertJahr;
        o.Objektzustand = Leer(f.Objektzustand);
        o.Zimmer = f.Zimmer;
        o.Wohnflaeche = f.Wohnflaeche;
        o.Nutzflaeche = f.Nutzflaeche;
        o.Grundstuecksflaeche = f.Grundstuecksflaeche;
        o.Kaufpreis = f.Kaufpreis;
        o.PreisAufAnfrage = f.PreisAufAnfrage;
        o.JnkmIst = f.JnkmIst;
        o.JnkmSoll = f.JnkmSoll;
        o.PreisProQm = f.Kaufpreis is not null && (f.Wohnflaeche ?? f.Nutzflaeche) is decimal fl && fl > 0 ? Math.Round(f.Kaufpreis.Value / fl, 2) : o.PreisProQm;
        o.Provision = Leer(f.Provision);
        o.Auftragsart = Leer(f.Auftragsart);
        o.AuftragBis = f.AuftragBis;
        o.Zustaendig = Leer(f.Zustaendig);
        o.Objektbeschreibung = Leer(f.Objektbeschreibung);
        o.Lagebeschreibung = Leer(f.Lagebeschreibung);
        o.Ausstattungsbeschreibung = Leer(f.Ausstattungsbeschreibung);
        o.InterneNotiz = Leer(f.InterneNotiz);
        o.InseratId = f.InseratId;
    }

    private async Task NebendatenSpeichernAsync(int objektId, ObjektForm f)
    {
        var merkmale = await db.ObjektMerkmale.Where(m => m.ObjektId == objektId).ToListAsync();
        db.ObjektMerkmale.RemoveRange(merkmale.Where(m => !f.Merkmale.Contains(m.MerkmalId)));
        foreach (var m in f.Merkmale.Distinct().Where(m => merkmale.All(x => x.MerkmalId != m)))
            db.ObjektMerkmale.Add(new ObjektMerkmal { ObjektId = objektId, MerkmalId = m });

        var ea = await db.Energieausweise.FindAsync(objektId);
        var hatAngaben = Leer(f.Effizienzklasse) is not null || Leer(f.Energiekennwert) is not null || Leer(f.Energietraeger) is not null;
        if (ea is null && hatAngaben) db.Energieausweise.Add(ea = new Energieausweis { ObjektId = objektId });
        if (ea is not null)
        {
            ea.Effizienzklasse = Leer(f.Effizienzklasse)?.ToUpperInvariant();
            ea.Energiekennwert = Leer(f.Energiekennwert);
            ea.Energietraeger = Leer(f.Energietraeger);
        }
        await db.SaveChangesAsync();
    }

    private async Task<ObjektForm> ListenAsync(ObjektForm f)
    {
        f.Objektarten = await db.Objektarten.AsNoTracking().Where(x => x.Aktiv).OrderBy(x => x.Sortierung).ToListAsync();
        f.Nutzungsarten = await db.Nutzungsarten.AsNoTracking().Where(x => x.Aktiv).OrderBy(x => x.Sortierung).ToListAsync();
        f.StatusListe = await db.Objektstatus.AsNoTracking().Where(x => x.Aktiv).OrderBy(x => x.Sortierung).ToListAsync();
        f.AlleMerkmale = await db.Merkmale.AsNoTracking().Where(x => x.Aktiv).OrderBy(x => x.Gruppe).ThenBy(x => x.Sortierung).ToListAsync();
        f.Inserate = await fotos.AuswahlAsync();
        return f;
    }
}
