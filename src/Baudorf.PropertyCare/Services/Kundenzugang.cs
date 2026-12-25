using System.Security.Claims;
using Baudorf.PropertyCare.Data;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Services;

public static class Rollen
{
    public const string Admin = "Admin";
    public const string Verwalter = "Verwalter";
    public const string Eigentuemer = "Eigentuemer";
    public static readonly string[] Alle = [Admin, Verwalter, Eigentuemer];

    public const string PolicyKunde = "Kunde";
    public const string PolicyVerwaltung = "Verwaltung";

    public static bool IstTeam(ClaimsPrincipal u) => u.IsInRole(Admin) || u.IsInRole(Verwalter);
}

/// <summary>
/// Wer darf welches Objekt sehen? Freigaben legt BAUDORF per E-Mail-Adresse an
/// (<see cref="ObjektZugang"/>); beim ersten Login wird die Freigabe mit dem
/// Baudorf-ID-Konto ("sub") verknüpft. Danach zählt nur noch "sub".
/// </summary>
public class Kundenzugang(PcDbContext db, ILogger<Kundenzugang> logger)
{
    public static string? Sub(ClaimsPrincipal u) => u.FindFirst("sub")?.Value;
    public static string? Email(ClaimsPrincipal u) => u.FindFirst("email")?.Value?.Trim().ToLowerInvariant();

    public async Task VerknuepfenAsync(ClaimsPrincipal u)
    {
        var sub = Sub(u);
        var email = Email(u);
        if (sub is null || email is null) return;
        var offen = await db.Zugaenge.Where(z => z.Sub == null && z.Email == email).ToListAsync();
        if (offen.Count == 0) return;
        foreach (var z in offen) z.Sub = sub;
        await db.SaveChangesAsync();
        logger.LogInformation("Kundenzugang: {Anzahl} Freigabe(n) mit Konto verknüpft.", offen.Count);
    }

    /// <summary>Objekte, die der Nutzer sehen darf. Team (Admin/Verwalter) sieht alle aktiven Objekte.</summary>
    public IQueryable<Objekt> Objekte(ClaimsPrincipal u)
    {
        var aktive = db.Objekte.Where(o => o.Aktiv);
        if (Rollen.IstTeam(u)) return aktive;
        var sub = Sub(u) ?? "-";
        return aktive.Where(o => o.Zugaenge.Any(z => z.Sub == sub));
    }

    public Task<bool> DarfAsync(ClaimsPrincipal u, int objektId) => Objekte(u).AnyAsync(o => o.Id == objektId);
}
