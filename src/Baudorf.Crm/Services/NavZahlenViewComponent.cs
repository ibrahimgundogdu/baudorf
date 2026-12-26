using Baudorf.Crm.Data;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Web;
using Baudorf.PropertyCare.Data;
using Baudorf.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

public sealed record NavZahlen(int Aufgaben, int Kontakte, int Objekte, int Deals, int Eingang, string Aktiv);
public sealed record CareNavZahlen(int Heute, int Entwuerfe, int Antworten, int Eingang, int Zugangsanfragen, string Aktiv);
public sealed record WebNavZahlen(int Immobilien, int Eingang, int Wartend, string Aktiv);

/// <summary>Seitenleiste mit Zählern. Nav "care-…" zeigt den Arbeitsbereich Property Care, "web-…" den von baudorf.de.</summary>
public class NavViewComponent(CrmDbContext db, CareStatus care, WebStatus web, EingangService eingang, IServiceProvider dienste) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(string aktiv, bool mobil = false)
    {
        if (aktiv.StartsWith("web-") && web.Aktiv && UserClaimsPrincipal.DarfWeb())
            return View(mobil ? "WebMobil" : "Web", new WebNavZahlen(
                await dienste.GetRequiredService<ApplicationDbContext>().Properties.CountAsync(),
                await db.Eingaenge.CountAsync(e => e.Quelle == EingangQuellen.Web && e.Status == EingangStatus.Neu),
                await dienste.GetRequiredService<ApplicationDbContext>().Kunden().Wartend().CountAsync(),
                aktiv));

        if (aktiv.StartsWith("care-") && care.Aktiv && UserClaimsPrincipal.DarfCare())
        {
            var pc = dienste.GetRequiredService<PcDbContext>();
            DateTime von = Ortszeit.Utc(Zeit.Jetzt.Date), bis = Ortszeit.Utc(Zeit.Jetzt.Date.AddDays(1));
            return View(mobil ? "CareMobil" : "Care", new CareNavZahlen(
                await pc.Besuche.CountAsync(b => b.Objekt.Aktiv && b.GeplantAm >= von && b.GeplantAm < bis && !pc.Berichte.Any(r => r.BesuchId == b.Id && r.Veroeffentlicht)),
                await pc.Berichte.CountAsync(b => !b.Veroeffentlicht),
                await pc.Hinweise.CountAsync(h => h.Veroeffentlicht && (h.Status == HinweisStatus.Freigegeben || h.Status == HinweisStatus.Rueckfrage)),
                await db.Eingaenge.CountAsync(e => e.Quelle == EingangQuellen.Care && e.Status == EingangStatus.Neu),
                await pc.Zugangsanfragen.CountAsync(a => a.Status == ZugangsanfrageStatus.Neu),
                aktiv));
        }

        var ich = UserClaimsPrincipal.Anzeigename();
        var zahlen = new NavZahlen(
            await db.Aktivitaeten.CountAsync(a => a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt && (a.Zustaendig == ich || a.Zustaendig == null)),
            await db.Kontakte.CountAsync(k => !k.Archiviert),
            await db.Objekte.CountAsync(),
            await db.Deals.CountAsync(d => !d.Phase.IstAbschluss && !d.Phase.IstVerloren),
            await eingang.Sichtbar(UserClaimsPrincipal).CountAsync(e => e.Status == EingangStatus.Neu),
            aktiv);
        return View(mobil ? "Mobil" : "Default", zahlen);
    }
}
