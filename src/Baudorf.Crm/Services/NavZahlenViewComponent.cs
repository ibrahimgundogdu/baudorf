using Baudorf.Crm.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

public sealed record NavZahlen(int Aufgaben, int Kontakte, int Objekte, int Deals, string Aktiv);

/// <summary>Seitenleiste mit Zählern (offene Aufgaben, Datensätze).</summary>
public class NavViewComponent(CrmDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(string aktiv, bool mobil = false)
    {
        var ich = UserClaimsPrincipal.Anzeigename();
        var zahlen = new NavZahlen(
            await db.Aktivitaeten.CountAsync(a => a.Typ == AktivitaetTypen.Aufgabe && !a.Erledigt && (a.Zustaendig == ich || a.Zustaendig == null)),
            await db.Kontakte.CountAsync(k => !k.Archiviert),
            await db.Objekte.CountAsync(),
            await db.Deals.CountAsync(d => !d.Phase.IstAbschluss && !d.Phase.IstVerloren),
            aktiv);
        return View(mobil ? "Mobil" : "Default", zahlen);
    }
}
