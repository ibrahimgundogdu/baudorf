using System.Net;
using Baudorf.Shared.Email;
using Baudorf.Web.Data;
using Baudorf.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.Web;

/// <summary>
/// Kundenkonto von baudorf.de, nur mit den Spalten, die das CRM lesen darf (siehe deploy/crm-web-zugang.sh).
/// Deshalb nie ganze <see cref="ApplicationUser"/> laden oder speichern.
/// </summary>
public sealed class Kundenzugang
{
    public string Id { get; init; } = "";
    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? Telefon { get; init; }
    public string? Firma { get; init; }
    public string? Beruf { get; init; }
    public string? Investorentyp { get; init; }
    public string? Grund { get; init; }
    public DateTimeOffset? AgbAm { get; init; }
    public DateTimeOffset ErstelltAm { get; init; }
    public bool Freigegeben { get; init; }
    public DateTimeOffset? FreigegebenAm { get; init; }

    public string Anzeige => string.IsNullOrWhiteSpace(Name) ? Email ?? "?" : Name;
    public bool Wartet => !Freigegeben && AgbAm is not null;
}

public static class WebKunden
{
    /// <summary>Alle Konten außer dem Personal: Admin und Redakteur sehen geschützte Immobilien immer.</summary>
    public static IQueryable<ApplicationUser> Kunden(this ApplicationDbContext db) =>
        db.Users.Where(u => !db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && (r.Name == "Admin" || r.Name == "Redakteur"))));

    /// <summary>Registrierung abgeschlossen (AGB akzeptiert), aber noch nicht freigegeben.</summary>
    public static IQueryable<ApplicationUser> Wartend(this IQueryable<ApplicationUser> q) => q.Where(u => !u.IstFreigegeben && u.AgbAkzeptiertAm != null);

    public static IQueryable<Kundenzugang> AlsZugang(this IQueryable<ApplicationUser> q) => q.Select(u => new Kundenzugang
    {
        Id = u.Id, Name = u.AnzeigeName, Email = u.Email, Telefon = u.PhoneNumber, Firma = u.Firma, Beruf = u.Beruf,
        Investorentyp = u.Investorentyp, Grund = u.Registrierungsgrund, AgbAm = u.AgbAkzeptiertAm, ErstelltAm = u.CreatedAt,
        Freigegeben = u.IstFreigegeben, FreigegebenAm = u.FreigegebenAm,
    });

    /// <summary>Die Sprache der Person ist nicht bekannt, deshalb deutsch mit kurzer englischer Fassung.</summary>
    public static Task FreigabeMeldenAsync(this IEmailService mail, Kundenzugang k, string baseUrl)
    {
        var name = WebUtility.HtmlEncode(k.Name?.Trim());
        var link = WebUtility.HtmlEncode(baseUrl + "/Identity/Account/Login?returnUrl=%2FImmobilien");
        return mail.SendAsync(k.Email!, "Ihr Zugang ist freigegeben", $"""
            <p>Guten Tag{(string.IsNullOrEmpty(name) ? "" : " " + name)},</p>
            <p>Ihr Zugang zu unseren Off-Market-Immobilien ist freigegeben. Nach der Anmeldung sehen Sie alle Details.</p>
            <p><a href="{link}" style="display:inline-block;padding:12px 22px;border-radius:8px;background:#181614;color:#FDFCFA;text-decoration:none">Immobilien ansehen</a></p>
            <p style="color:#5C5550">Your access to our off-market properties has been approved. Sign in to see all details.</p>
            <p>Mit freundlichen Grüßen<br>Baudorf Immobilien GmbH</p>
            """, CancellationToken.None, "Baudorf Immobilien");
    }
}
