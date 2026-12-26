using Baudorf.Crm.Data;
using Baudorf.Crm.Models;
using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Baudorf.Crm.Services.Sprache;

namespace Baudorf.Crm.Controllers;

[Route("kontakte")]
public class KontakteController(CrmDbContext db, FeedService feed, MatchingService matching, VerlaufService verlauf) : CrmController
{
    private const int ProSeite = 50;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? art, int? rolle, int? merkmal, string sort = "name", int seite = 1)
    {
        q = Leer(q);
        var basis = db.Kontakte.AsNoTracking().Where(k => !k.Archiviert);
        if (q is not null)
        {
            var muster = "%" + q.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            basis = basis.Where(k => EF.Functions.ILike(k.Anzeigename ?? "", muster)
                                  || (k.Firma != null && EF.Functions.ILike(k.Firma.Firmenname ?? "", muster))
                                  || k.Kommunikation.Any(c => EF.Functions.ILike(c.Wert, muster))
                                  || k.Adressen.Any(a => EF.Functions.ILike(a.Ort ?? "", muster)));
        }
        if (rolle is not null) basis = basis.Where(k => k.Rollen.Any(r => r.KontaktrolleId == rolle));
        if (merkmal is not null) basis = basis.Where(k => k.Merkmale.Any(m => m.MerkmalId == merkmal));

        var personen = await basis.CountAsync(k => k.Kontaktart == Kontaktarten.Person);
        var unternehmen = await basis.CountAsync(k => k.Kontaktart == Kontaktarten.Unternehmen);
        if (art is Kontaktarten.Person or Kontaktarten.Unternehmen) basis = basis.Where(k => k.Kontaktart == art);
        var gesamt = art == Kontaktarten.Person ? personen : art == Kontaktarten.Unternehmen ? unternehmen : personen + unternehmen;

        basis = sort switch
        {
            "zuletzt" => basis.OrderByDescending(k => k.LetzterKontaktAm == null ? 0 : 1).ThenByDescending(k => k.LetzterKontaktAm).ThenBy(k => k.Anzeigename),
            "neu" => basis.OrderByDescending(k => k.ErstelltAm).ThenByDescending(k => k.Id),
            // Altdaten mit "-", "(" o. ä. am Namensanfang ans Ende
            _ => basis.OrderByDescending(k => k.Anzeigename != null && System.Text.RegularExpressions.Regex.IsMatch(k.Anzeigename, "^[[:alpha:]]"))
                      .ThenBy(k => k.Anzeigename)
        };
        seite = Math.Clamp(seite, 1, Math.Max(1, (int)Math.Ceiling(gesamt / (double)ProSeite)));

        var zeilen = await basis.Skip((seite - 1) * ProSeite).Take(ProSeite)
            .Select(k => new KontaktZeile
            {
                Id = k.Id,
                Name = k.Anzeigename ?? "",
                IstFirma = k.Kontaktart == Kontaktarten.Unternehmen,
                Firma = k.Firma != null ? k.Firma.Firmenname : null,
                FirmaId = k.FirmaId,
                Position = k.Position,
                Email = k.Kommunikation.Where(c => c.Kanal == Kanaele.EMail).OrderByDescending(c => c.IstPrimaer).Select(c => c.Wert).FirstOrDefault(),
                Telefon = k.Kommunikation.Where(c => c.Kanal == Kanaele.Mobil || c.Kanal == Kanaele.Telefon)
                    .OrderByDescending(c => c.IstPrimaer).ThenByDescending(c => c.Kanal == Kanaele.Mobil).Select(c => c.Wert).FirstOrDefault(),
                Ort = k.Adressen.OrderByDescending(a => a.IstPrimaer).Select(a => a.Ort).FirstOrDefault()
                      ?? (k.Firma != null ? k.Firma.Adressen.OrderByDescending(a => a.IstPrimaer).Select(a => a.Ort).FirstOrDefault() : null),
                Rollen = k.Rollen.OrderBy(r => r.Rolle.Sortierung).Select(r => r.Rolle.Name).Take(3).ToList(),
                LetzterKontakt = k.LetzterKontaktAm,
                Zustaendig = k.Zustaendig,
                Warnung = k.Warnhinweis != null,
                Suchprofile = k.Suchprofile.Count(s => s.Aktiv)
            }).ToListAsync();

        return View(new KontakteVm
        {
            Q = q, Art = art, Rolle = rolle, Merkmal = merkmal, Sort = sort, Seite = seite, ProSeite = ProSeite,
            Gesamt = gesamt, Personen = personen, Unternehmen = unternehmen, Zeilen = zeilen,
            Rollen = await db.Kontaktrollen.AsNoTracking().Where(r => r.Aktiv).OrderBy(r => r.Sortierung).ToListAsync(),
            Merkmale = await db.Merkmale.AsNoTracking().Where(m => m.Aktiv && m.Gruppe != "Ausstattung").OrderBy(m => m.Gruppe).ThenBy(m => m.Sortierung).ToListAsync()
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, string tab = "aktivitaet")
    {
        var k = await db.Kontakte.AsNoTracking()
            .Include(x => x.Firma)
            .Include(x => x.Quelle)
            .Include(x => x.Mitarbeiter.Where(m => !m.Archiviert))
            .Include(x => x.Kommunikation)
            .Include(x => x.Adressen)
            .Include(x => x.Rollen).ThenInclude(r => r.Rolle)
            .Include(x => x.Merkmale).ThenInclude(m => m.Merkmal)
            .Include(x => x.Suchprofile).ThenInclude(s => s.Merkmale).ThenInclude(m => m.Merkmal)
            .Include(x => x.Suchprofile).ThenInclude(s => s.Objektarten).ThenInclude(o => o.Objektart)
            .Include(x => x.Deals).ThenInclude(d => d.Phase)
            .Include(x => x.Deals).ThenInclude(d => d.Objekt)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (k is null) return NotFound();

        // Für das Matching braucht das Profil den Kontakt mit Merkmalen
        foreach (var s in k.Suchprofile) s.Kontakt = k;
        var matches = new List<MatchErgebnis>();
        foreach (var s in k.Suchprofile.Where(s => s.Aktiv))
            matches.AddRange(await matching.FuerProfilAsync(s, MatchingService.MindestScore));

        var objekte = await db.ObjektKontakte.AsNoTracking().Where(ok => ok.KontaktId == id)
            .Include(ok => ok.Objekt).ThenInclude(o => o.Objektstatus).ToListAsync();

        return View(new KontaktVm
        {
            Kontakt = k,
            Tab = tab,
            Feed = await feed.LadenAsync(kontaktId: id, anzahl: 60),
            OffeneAufgaben = await db.Aktivitaeten.AsNoTracking()
                .Where(a => a.KontaktId == id && a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt)
                .OrderBy(a => a.FaelligAm == null).ThenBy(a => a.FaelligAm).ToListAsync(),
            Beziehungen = await db.KontaktBeziehungen.AsNoTracking()
                .Where(b => b.KontaktId == id || b.ZielKontaktId == id)
                .Include(b => b.Kontakt).Include(b => b.ZielKontakt).ToListAsync(),
            Objekte = objekte.Select(ok => (ok.Objekt, ok.Rolle)).ToList(),
            Matches = matches.GroupBy(m => m.Objekt.Id).Select(g => g.OrderByDescending(m => m.Score).First())
                .OrderByDescending(m => m.Score).ToList(),
            Kategorien = await db.Aktivitaetskategorien.AsNoTracking().Where(c => c.Aktiv).OrderBy(c => c.Sortierung).ToListAsync()
        });
    }

    // ---------------- Anlegen / Bearbeiten

    [HttpGet("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu(string art = Kontaktarten.Person, int? firmaId = null)
    {
        var f = new KontaktForm { Kontaktart = art == Kontaktarten.Unternehmen ? art : Kontaktarten.Person, Zustaendig = Ich };
        if (firmaId is not null && await db.Kontakte.FindAsync(firmaId) is { Kontaktart: Kontaktarten.Unternehmen } firma)
        {
            f.FirmaId = firma.Id;
            f.FirmaName = firma.Firmenname;
        }
        return View("Formular", await ListenAsync(f));
    }

    [HttpPost("neu"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Neu(KontaktForm f)
    {
        Pruefen(f);
        if (!ModelState.IsValid) return View("Formular", await ListenAsync(f));
        var k = new Kontakt { ErstelltAm = Zeit.Jetzt };
        Uebernehmen(f, k);
        db.Kontakte.Add(k);
        await db.SaveChangesAsync();
        await KommunikationSpeichernAsync(k.Id, f);
        await ZuordnungenSpeichernAsync(k.Id, f);
        verlauf.Protokoll("Kontakt", k.Id, "Kontakt angelegt");
        await db.SaveChangesAsync();
        Hinweis("Kontakt angelegt.");
        return Redirect($"/kontakte/{k.Id}");
    }

    [HttpGet("{id:int}/bearbeiten"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id)
    {
        var k = await db.Kontakte.AsNoTracking().Include(x => x.Firma).Include(x => x.Kommunikation).Include(x => x.Adressen)
            .Include(x => x.Rollen).Include(x => x.Merkmale).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id);
        if (k is null) return NotFound();
        string? kanal(string c) => k.Kommunikation.Where(x => x.Kanal == c).OrderByDescending(x => x.IstPrimaer).Select(x => x.Wert).FirstOrDefault();
        var adr = k.Adressen.OrderByDescending(a => a.IstPrimaer).FirstOrDefault();
        var f = new KontaktForm
        {
            Id = k.Id, Kontaktart = k.Kontaktart, Anrede = k.Anrede, Titel = k.Titel, Vorname = k.Vorname, Nachname = k.Nachname,
            Firmenname = k.Firmenname, FirmaId = k.FirmaId, FirmaName = k.Firma?.Firmenname, Position = k.Position,
            Geburtsdatum = k.Geburtsdatum, QuelleId = k.QuelleId, Zustaendig = k.Zustaendig, Warnhinweis = k.Warnhinweis,
            Werbeeinwilligung = k.Werbeeinwilligung,
            Email = kanal(Kanaele.EMail), Telefon = kanal(Kanaele.Telefon), Mobil = kanal(Kanaele.Mobil), Webseite = kanal(Kanaele.Webseite),
            Strasse = adr?.Strasse, Plz = adr?.Plz, Ort = adr?.Ort, Land = adr?.Land,
            Rollen = k.Rollen.Select(r => r.KontaktrolleId).ToList(),
            Merkmale = k.Merkmale.Select(m => m.MerkmalId).ToList()
        };
        return View("Formular", await ListenAsync(f));
    }

    [HttpPost("{id:int}/bearbeiten"), Authorize(Policy = CrmRollen.PolicyBearbeiten)]
    public async Task<IActionResult> Bearbeiten(int id, KontaktForm f)
    {
        f.Id = id;
        var k = await db.Kontakte.Include(x => x.Firma).FirstOrDefaultAsync(x => x.Id == id);
        if (k is null) return NotFound();
        Pruefen(f);
        if (f.FirmaId == id) ModelState.AddModelError(nameof(f.FirmaId), T("Ein Kontakt kann nicht seine eigene Firma sein."));
        if (!ModelState.IsValid) return View("Formular", await ListenAsync(f));

        var quellen = await db.Quellen.ToDictionaryAsync(q => q.Id, q => q.Name);
        var neueFirma = f.FirmaId is null ? null : await db.Kontakte.Where(x => x.Id == f.FirmaId).Select(x => x.Firmenname).FirstOrDefaultAsync();
        var diff = VerlaufService.Diff([
            ("Anrede", k.Anrede, Leer(f.Anrede)), ("Titel", k.Titel, Leer(f.Titel)),
            ("Vorname", k.Vorname, Leer(f.Vorname)), ("Nachname", k.Nachname, Leer(f.Nachname)),
            ("Firmenname", k.Firmenname, Leer(f.Firmenname)), ("Firma", k.Firma?.Firmenname, neueFirma),
            ("Position", k.Position, Leer(f.Position)), ("Geburtsdatum", k.Geburtsdatum, f.Geburtsdatum),
            ("Quelle", k.QuelleId is null ? null : quellen.GetValueOrDefault(k.QuelleId.Value), f.QuelleId is null ? null : quellen.GetValueOrDefault(f.QuelleId.Value)),
            ("Zuständig", k.Zustaendig, Leer(f.Zustaendig)), ("Warnhinweis", k.Warnhinweis, Leer(f.Warnhinweis)),
            ("Werbeeinwilligung", k.Werbeeinwilligung, f.Werbeeinwilligung)
        ]);
        Uebernehmen(f, k);
        k.GeaendertAm = Zeit.Jetzt;
        var diffKom = await KommunikationSpeichernAsync(id, f);
        await ZuordnungenSpeichernAsync(id, f);
        var gesamt = string.Join('\n', new[] { diff, diffKom }.Where(d => d is not null));
        if (gesamt.Length > 0) verlauf.Protokoll("Kontakt", id, "Kontakt bearbeitet", gesamt);
        await db.SaveChangesAsync();
        Hinweis("Änderungen gespeichert.");
        return Redirect($"/kontakte/{id}");
    }

    [HttpPost("{id:int}/archivieren"), Authorize(Policy = CrmRollen.PolicyAdmin)]
    public async Task<IActionResult> Archivieren(int id)
    {
        var k = await db.Kontakte.FindAsync(id);
        if (k is null) return NotFound();
        k.Archiviert = true;
        k.GeaendertAm = Zeit.Jetzt;
        verlauf.Protokoll("Kontakt", id, "Kontakt archiviert");
        await db.SaveChangesAsync();
        Hinweis(TF("{0} wurde archiviert.", k.Anzeigename));
        return Redirect("/kontakte");
    }

    // ---------------- Hilfen

    private void Pruefen(KontaktForm f)
    {
        if (f.Kontaktart == Kontaktarten.Unternehmen)
        {
            if (Leer(f.Firmenname) is null) ModelState.AddModelError(nameof(f.Firmenname), T("Bitte den Firmennamen eingeben."));
        }
        else if (Leer(f.Vorname) is null && Leer(f.Nachname) is null)
        {
            ModelState.AddModelError(nameof(f.Nachname), T("Bitte Vor- oder Nachnamen eingeben."));
        }
    }

    private static void Uebernehmen(KontaktForm f, Kontakt k)
    {
        k.Kontaktart = f.Kontaktart == Kontaktarten.Unternehmen ? Kontaktarten.Unternehmen : Kontaktarten.Person;
        var firma = k.Kontaktart == Kontaktarten.Unternehmen;
        // CHECK-Constraint: Unternehmen ohne Vor-/Nachname/Firma, Person ohne Firmenname
        k.Firmenname = firma ? Leer(f.Firmenname) : null;
        k.Vorname = firma ? null : Leer(f.Vorname);
        k.Nachname = firma ? null : Leer(f.Nachname);
        k.Anrede = firma ? null : Leer(f.Anrede);
        k.Titel = firma ? null : Leer(f.Titel);
        k.FirmaId = firma ? null : f.FirmaId;
        k.Position = firma ? null : Leer(f.Position);
        k.Geburtsdatum = firma ? null : f.Geburtsdatum;
        k.QuelleId = f.QuelleId;
        k.Zustaendig = Leer(f.Zustaendig);
        k.Warnhinweis = Leer(f.Warnhinweis);
        k.Werbeeinwilligung = f.Werbeeinwilligung;
    }

    /// <summary>Primäre E-Mail/Telefon/Mobil/Webseite + primäre Adresse setzen. Gibt Diff-Zeilen zurück.</summary>
    private async Task<string?> KommunikationSpeichernAsync(int kontaktId, KontaktForm f)
    {
        var vorhanden = await db.Kommunikation.Where(c => c.KontaktId == kontaktId).ToListAsync();
        var aenderungen = new List<(string, object?, object?)>();
        foreach (var (kanal, wert) in new[] { (Kanaele.EMail, f.Email), (Kanaele.Telefon, f.Telefon), (Kanaele.Mobil, f.Mobil), (Kanaele.Webseite, f.Webseite) })
        {
            var neu = Leer(wert);
            var alt = vorhanden.Where(c => c.Kanal == kanal).OrderByDescending(c => c.IstPrimaer).FirstOrDefault();
            if (alt is null && neu is null) continue;
            aenderungen.Add((kanal, alt?.Wert, neu));
            if (alt is null) db.Kommunikation.Add(new Kommunikation { KontaktId = kontaktId, Kanal = kanal, Wert = neu!, IstPrimaer = true });
            else if (neu is null) db.Kommunikation.Remove(alt);
            else alt.Wert = neu;
        }

        var adressen = await db.Adressen.Where(a => a.KontaktId == kontaktId).ToListAsync();
        var adr = adressen.OrderByDescending(a => a.IstPrimaer).FirstOrDefault();
        var neuAdr = new[] { Leer(f.Strasse), Leer(f.Plz), Leer(f.Ort), Leer(f.Land) };
        string? text(string?[] t) => string.Join(", ", t.Where(x => x is not null)) is { Length: > 0 } s ? s : null;
        if (adr is null && neuAdr.Any(x => x is not null))
        {
            db.Adressen.Add(new Adresse
            {
                KontaktId = kontaktId, IstPrimaer = true,
                Adressart = f.Kontaktart == Kontaktarten.Unternehmen ? "Geschäftlich" : "Privat",
                Strasse = neuAdr[0], Plz = neuAdr[1], Ort = neuAdr[2], Land = neuAdr[3]
            });
            aenderungen.Add(("Adresse", null, text(neuAdr)));
        }
        else if (adr is not null)
        {
            var altText = text([adr.Strasse, adr.Plz, adr.Ort, adr.Land]);
            aenderungen.Add(("Adresse", altText, text(neuAdr)));
            if (neuAdr.All(x => x is null)) db.Adressen.Remove(adr);
            else { adr.Strasse = neuAdr[0]; adr.Plz = neuAdr[1]; adr.Ort = neuAdr[2]; adr.Land = neuAdr[3]; }
        }
        return VerlaufService.Diff(aenderungen);
    }

    private async Task ZuordnungenSpeichernAsync(int kontaktId, KontaktForm f)
    {
        var rollen = await db.KontaktRollen.Where(r => r.KontaktId == kontaktId).ToListAsync();
        db.KontaktRollen.RemoveRange(rollen.Where(r => !f.Rollen.Contains(r.KontaktrolleId)));
        foreach (var r in f.Rollen.Distinct().Where(r => rollen.All(x => x.KontaktrolleId != r)))
            db.KontaktRollen.Add(new KontaktRolle { KontaktId = kontaktId, KontaktrolleId = r });

        var merkmale = await db.KontaktMerkmale.Where(m => m.KontaktId == kontaktId).ToListAsync();
        db.KontaktMerkmale.RemoveRange(merkmale.Where(m => !f.Merkmale.Contains(m.MerkmalId)));
        foreach (var m in f.Merkmale.Distinct().Where(m => merkmale.All(x => x.MerkmalId != m)))
            db.KontaktMerkmale.Add(new KontaktMerkmal { KontaktId = kontaktId, MerkmalId = m });
        await db.SaveChangesAsync();
    }

    private async Task<KontaktForm> ListenAsync(KontaktForm f)
    {
        f.Quellen = await db.Quellen.AsNoTracking().Where(q => q.Aktiv).OrderBy(q => q.Sortierung).ToListAsync();
        f.AlleRollen = await db.Kontaktrollen.AsNoTracking().Where(r => r.Aktiv).OrderBy(r => r.Sortierung).ToListAsync();
        f.AlleMerkmale = await db.Merkmale.AsNoTracking().Where(m => m.Aktiv && m.Gruppe != "Ausstattung").OrderBy(m => m.Gruppe).ThenBy(m => m.Sortierung).ToListAsync();
        if (f.FirmaId is not null && f.FirmaName is null)
            f.FirmaName = await db.Kontakte.Where(k => k.Id == f.FirmaId).Select(k => k.Firmenname).FirstOrDefaultAsync();
        return f;
    }
}
