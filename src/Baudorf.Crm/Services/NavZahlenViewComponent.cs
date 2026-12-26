using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.PropertyCare.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

public sealed record NavZahlen(int Aufgaben, int Kontakte, int Objekte, int Deals, int Eingang, string Aktiv, bool Care);
public sealed record CareNavZahlen(int Heute, int Entwuerfe, int Antworten, int Eingang, string Aktiv);

/// <summary>Seitenleiste mit Zählern. Seiten mit Nav "care-…" zeigen den Arbeitsbereich Property Care.</summary>
public class NavViewComponent(CrmDbContext db, CareStatus care, EingangService eingang, IServiceProvider dienste) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(string aktiv, bool mobil = false)
    {
        var darfCare = care.Aktiv && UserClaimsPrincipal.DarfCare();
        if (darfCare && aktiv.StartsWith("care-"))
        {
            var pc = dienste.GetRequiredService<PcDbContext>();
            DateTime von = Ortszeit.Utc(Zeit.Jetzt.Date), bis = Ortszeit.Utc(Zeit.Jetzt.Date.AddDays(1));
            return View(mobil ? "CareMobil" : "Care", new CareNavZahlen(
                await pc.Besuche.CountAsync(b => b.Objekt.Aktiv && b.GeplantAm >= von && b.GeplantAm < bis && !pc.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht)),
                await pc.Berichte.CountAsync(b => !b.Veroeffentlicht),
                await pc.Hinweise.CountAsync(h => h.Veroeffentlicht && (h.Status == HinweisStatus.Freigegeben || h.Status == HinweisStatus.Rueckfrage)),
                await db.Eingaenge.CountAsync(e => e.Quelle == EingangQuellen.Care && e.Status == EingangStatus.Neu),
                aktiv));
        }

        var ich = UserClaimsPrincipal.Anzeigename();
        var zahlen = new NavZahlen(
            await db.Aktivitaeten.CountAsync(a => a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt && (a.Zustaendig == ich || a.Zustaendig == null)),
            await db.Kontakte.CountAsync(k => !k.Archiviert),
            await db.Objekte.CountAsync(),
            await db.Deals.CountAsync(d => !d.Phase.IstAbschluss && !d.Phase.IstVerloren),
            await eingang.Sichtbar(UserClaimsPrincipal).CountAsync(e => e.Status == EingangStatus.Neu),
            aktiv, darfCare);
        return View(mobil ? "Mobil" : "Default", zahlen);
    }
}
