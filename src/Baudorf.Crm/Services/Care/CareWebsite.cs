using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Baudorf.Crm.Services.Web;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services.Care;

public enum FeldArt { Zeile, Text, Liste, Html, Zahl }

/// <summary>
/// Ein Eingabefeld eines Website-Eintrags. Name = Eigenschaft der Entität, bei zweisprachigen Feldern ohne "De"/"En".
/// Listen haben einen Eintrag je Zeile.
/// </summary>
public sealed record Webfeld(string Name, string Titel, int Max, FeldArt Art = FeldArt.Zeile, bool Zweisprachig = true, bool Pflicht = true, string? Hinweis = null, int Zeilen = 3)
{
    public IEnumerable<string> Namen => Zweisprachig ? [Name + "De", Name + "En"] : [Name];
}

/// <summary>Beschreibung eines Bereichs der Website für Liste und Formular.</summary>
public sealed record Webbereich(string Pfad, string Nav, string Titel, string Untertitel, string Neu, string Icon, string LoeschFrage, Webfeld[] Felder, bool MitFoto = false)
{
    /// <summary>Name im Protokoll</summary>
    public string Entitaet { get; init; } = "";
}

/// <summary>Fotos der Website: Ablage in drei Größen und Aufräumen nicht mehr verwendeter Dateien.</summary>
public sealed class CareFotos(PcDbContext db, IDateiSpeicher speicher, ILogger<CareFotos> logger)
{
    /// <summary>Adresse im CRM; ohne eigenes Foto das mitgelieferte Bild.</summary>
    public static string Url(Guid? foto, string standard, int groesse = 960) => foto is Guid g ? $"/care/fotos/datei/{g:N}/{groesse}" : $"/img/care-{standard}.webp";

    public async Task<WebFoto> SpeichernAsync(IFormFile[] dateien, int breite, CancellationToken ct)
    {
        var f = new WebFoto { Id = Guid.NewGuid(), Breite = breite };
        try
        {
            for (var i = 0; i < dateien.Length; i++)
            {
                await using var s = dateien[i].OpenReadStream();
                await speicher.SpeichernAsync(s, WebFoto.Pfad(f.Id, WebFoto.Groessen[i]), "image/jpeg", ct);
            }
            db.WebFotos.Add(f);
            await db.SaveChangesAsync(ct);
        }
        catch { await DateienLoeschenAsync(f.Id); throw; }
        return f;
    }

    public Task<bool> GibtEsAsync(Guid id) => db.WebFotos.AnyAsync(f => f.Id == id);

    /// <summary>Löscht Fotos, die seit einem Tag auf keiner Seite mehr stehen (ersetzt oder hochgeladen und nie gespeichert).</summary>
    public async Task AufraeumenAsync()
    {
        var grenze = DateTime.UtcNow.AddDays(-1);
        var alte = await db.WebFotos.Where(f => f.ErstelltAm < grenze && !db.WebLeistungen.Any(l => l.FotoId == f.Id)
            && !db.WebArtikel.Any(a => a.FotoId == f.Id) && !db.WebFotoPlaetze.Any(p => p.FotoId == f.Id)).Take(20).ToListAsync();
        if (alte.Count == 0) return;
        db.WebFotos.RemoveRange(alte);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException e) { logger.LogWarning(e, "Alte Fotos der Website wurden nicht aufgeräumt."); db.ChangeTracker.Clear(); return; }
        foreach (var f in alte) await DateienLoeschenAsync(f.Id);
    }

    private async Task DateienLoeschenAsync(Guid id)
    {
        foreach (var g in WebFoto.Groessen)
        {
            try { await speicher.LoeschenAsync(WebFoto.Pfad(id, g)); }
            catch (Exception e) { logger.LogWarning(e, "Foto {Foto} konnte nicht gelöscht werden.", id); }
        }
    }

    public static async Task<bool> IstJpegAsync(IFormFile? f, CancellationToken ct)
    {
        if (f is null || f.Length is < 1000 or > 5 * 1024 * 1024) return false;
        var k = new byte[3];
        await using var s = f.OpenReadStream();
        return await s.ReadAtLeastAsync(k, 3, false, ct) == 3 && k[0] == 0xFF && k[1] == 0xD8 && k[2] == 0xFF;
    }
}

/// <summary>HTML für baudorf-propertycare.de: gleiche Regeln wie baudorf.de, dazu echte Aufzählungen und Zeilenumbrüche.</summary>
public static partial class CareHtml
{
    /// <summary>Zeichen für einen Umbruch ohne Abstand. Der Editor kennt nur Absätze.</summary>
    public const string Umbruch = "↵";

    public static string FuerEditor(string? html) => Br().Replace((html ?? "").Replace("\r", ""), m => $" {Umbruch} ");

    public static string? Saeubern(string? html)
    {
        html = WebHtml.Saeubern(html);
        if (html is null) return null;
        var dok = new HtmlParser().ParseDocument("<body>" + html + "</body>");
        foreach (var s in dok.QuerySelectorAll("span.ql-ui").ToList()) s.Remove();
        foreach (var ol in dok.QuerySelectorAll("ol").Where(o => o.Children.Any(li => li.HasAttribute("data-list"))).ToList()) ListenTrennen(dok, ol);
        foreach (var e in dok.QuerySelectorAll("[class],[contenteditable]").ToList()) { e.RemoveAttribute("class"); e.RemoveAttribute("contenteditable"); }
        foreach (var bild in dok.QuerySelectorAll("img").ToList()) bild.Remove(); // fremde Bilder blockiert die Website ohnehin
        foreach (var a in dok.QuerySelectorAll("a[target]").ToList()) a.SetAttribute("rel", "noopener");
        foreach (var p in dok.QuerySelectorAll("p").Where(p => p.TextContent.Trim('\u00a0', ' ', '\n') == "").ToList()) p.Remove();
        var r = UmbruchZeichen().Replace(dok.Body!.InnerHtml, "<br>").Trim();
        return r == "" ? null : r;
    }

    /// <summary>Der Editor legt Punkte und Nummern gemeinsam in ein &lt;ol&gt;; daraus werden getrennte ul und ol.</summary>
    private static void ListenTrennen(IDocument dok, IElement ol)
    {
        IElement? liste = null;
        foreach (var li in ol.Children.ToList())
        {
            var tag = li.GetAttribute("data-list") == "bullet" ? "ul" : "ol";
            li.RemoveAttribute("data-list");
            if (liste is null || !liste.LocalName.Equals(tag))
            {
                liste = dok.CreateElement(tag);
                ol.Before(liste);
            }
            liste.AppendChild(li);
        }
        ol.Remove();
    }

    [GeneratedRegex(@"<br\s*/?>(?!\s*</p>)")] private static partial Regex Br();
    [GeneratedRegex(@"(\s|&nbsp;)*↵(\s|&nbsp;)*")] private static partial Regex UmbruchZeichen();
}
