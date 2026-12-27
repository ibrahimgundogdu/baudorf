using System.Reflection;
using Baudorf.PropertyCare.Data;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.PropertyCare.Services;

/// <summary>Übernimmt die ursprünglichen Inhalte einmalig in die Datenbank. Danach gehört alles dem CRM.</summary>
internal static class Startinhalte
{
    public static readonly string[] Rechtsseiten = ["impressum", "datenschutz", "vertragsbedingungen"];

    public static async Task AnlegenAsync(PcDbContext db)
    {
        if (await db.WebAngaben.AnyAsync(a => a.Schluessel == WebAngabe.Uebernommen)) return;
        db.WebLeistungen.AddRange(Leistungen());
        db.WebMandate.AddRange(Mandate());
        db.WebFragen.AddRange(Fragen());
        db.WebArtikel.AddRange(Artikel());
        db.WebRecht.AddRange(Recht());
        db.WebAngaben.Add(new() { Schluessel = WebAngabe.Uebernommen, Wert = "1" });
        await db.SaveChangesAsync();
    }

    private static string Zeilen(IEnumerable<Txt>? t, bool en) => string.Join('\n', (t ?? []).Select(x => en ? x.En : x.De));

    public static WebLeistung[] Leistungen() => Vorlage.Leistungen.Select((l, i) => new WebLeistung
    {
        Reihenfolge = i + 1, Aktiv = true, Slug = l.Slug, Kennung = l.Kennung,
        Anliegen = l.Slug switch { "nachlassbetreuung" => "nachlass", "leerstand-abwesenheit" => "leerstand", "neubau-bautraeger" => "neubau", "auszug-express" => "auszug", _ => l.Slug },
        TitelDe = l.Titel.De, TitelEn = l.Titel.En, ClaimDe = l.Claim.De, ClaimEn = l.Claim.En, IntroDe = l.Intro.De, IntroEn = l.Intro.En,
        KurzDe = l.Kurz.De, KurzEn = l.Kurz.En, TagDe = l.Tag.De, TagEn = l.Tag.En,
        FuerWenDe = Zeilen(l.FuerWen, false), FuerWenEn = Zeilen(l.FuerWen, true), PunkteDe = Zeilen(l.Punkte, false), PunkteEn = Zeilen(l.Punkte, true),
        GrenzeDe = l.Grenze?.De, GrenzeEn = l.Grenze?.En, Standardbild = l.Bild.Standard,
    }).ToArray();

    public static WebMandat[] Mandate() => Vorlage.Mandate.Select((m, i) => new WebMandat
    {
        Reihenfolge = i + 1, Aktiv = true, Name = m.Name, FuerDe = m.Fuer.De, FuerEn = m.Fuer.En, TextDe = m.Text.De, TextEn = m.Text.En,
        PunkteDe = Zeilen(m.Punkte, false), PunkteEn = Zeilen(m.Punkte, true), AbschlussDe = m.Abschluss.De, AbschlussEn = m.Abschluss.En, Hervorgehoben = m.Hervorgehoben,
    }).ToArray();

    public static WebFrage[] Fragen() => Vorlage.Fragen.Select((f, i) => new WebFrage
    {
        Reihenfolge = i + 1, Aktiv = true, FrageDe = f.F.De, FrageEn = f.F.En, AntwortDe = f.A.De, AntwortEn = f.A.En,
    }).ToArray();

    public static WebArtikel[] Artikel() => Vorlage.Ratgeber.Select((a, i) => new WebArtikel
    {
        Reihenfolge = i + 1, Aktiv = true, Slug = a.Slug, KategorieDe = a.Kategorie.De, KategorieEn = a.Kategorie.En, TitelDe = a.Titel.De, TitelEn = a.Titel.En,
        TeaserDe = a.Teaser.De, TeaserEn = a.Teaser.En, Minuten = a.Minuten, TextDe = a.Html.De, TextEn = a.Html.En,
        ChecklisteDe = Zeilen(a.Checkliste, false), ChecklisteEn = Zeilen(a.Checkliste, true), Standardbild = a.Bild.Standard,
    }).ToArray();

    public static WebRecht[] Recht() => Rechtsseiten.Select(slug =>
    {
        using var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream($"Startinhalte.{slug}.html")!);
        return new WebRecht { Slug = slug, Html = r.ReadToEnd() };
    }).ToArray();
}
