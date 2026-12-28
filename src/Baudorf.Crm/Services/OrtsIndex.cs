using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Baudorf.Crm.Data;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Crm.Services;

public enum OrtsArt { Ort, Kreis, Bundesland, Region, Bundesweit }

public sealed record OrtInfo(string Ort, string? Kreis, string? Bundesland, double? Breite, double? Laenge);

/// <summary>Ein aufgelöster Ortsbegriff aus einem Suchprofil.</summary>
public sealed record OrtsBegriff(string Text, OrtsArt Art, string Schluessel, OrtInfo? Ort, int? RadiusKm, HashSet<string>? RegionOrte);

/// <summary>
/// Orte/Kreise/Bundesländer aus ref.Postleitzahl (einmal geladen). Löst die frei getippten
/// Ortsangaben der Suchprofile auf ("Ddorf", "NRW", "Düsseldorf20", "100 km um Korschenbroich").
/// </summary>
public partial class OrtsIndex(IServiceScopeFactory scopes)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Dictionary<string, OrtInfo>? _orte;
    private Dictionary<string, OrtInfo>? _plz;
    private Dictionary<string, string>? _kreise;      // normalisiert → Name
    private Dictionary<string, string>? _laender;     // normalisiert → Name
    private List<string>? _ortSchluessel;

    private static readonly Dictionary<string, string> Kurzformen = new()
    {
        ["nrw"] = "nordrhein-westfalen", ["bawue"] = "baden-wuerttemberg", ["bw"] = "baden-wuerttemberg",
        ["bay"] = "bayern", ["nds"] = "niedersachsen", ["rlp"] = "rheinland-pfalz", ["sh"] = "schleswig-holstein",
        ["ddorf"] = "duesseldorf", ["d dorf"] = "duesseldorf", ["dus"] = "duesseldorf", ["gkirchen"] = "gelsenkirchen",
        ["hhaus"] = "heiligenhaus", ["ffm"] = "frankfurt am main", ["frankfurt"] = "frankfurt am main",
        ["muelheim"] = "muelheim an der ruhr", ["dortm"] = "dortmund", ["mg"] = "moenchengladbach",
    };

    private static readonly string[] Bundesweit = ["bundesweit", "deutschland", "ganz deutschland", "de", "brd", "deutschlandweit", "ueberall", "egal"];

    private static readonly Dictionary<string, string[]> Regionen = new()
    {
        ["ruhrgebiet"] = ["dortmund", "essen", "duisburg", "bochum", "gelsenkirchen", "oberhausen", "herne", "muelheim an der ruhr",
            "bottrop", "recklinghausen", "hagen", "hamm", "gladbeck", "witten", "marl", "castrop-rauxel", "dorsten", "unna",
            "herten", "luenen", "dinslaken", "moers", "hattingen", "schwerte", "kamen", "bergkamen", "waltrop", "datteln", "haltern am see"],
        ["bergisches land"] = ["wuppertal", "solingen", "remscheid", "velbert", "wermelskirchen", "radevormwald", "haan",
            "mettmann", "wuelfrath", "heiligenhaus", "bergisch gladbach", "leichlingen", "burscheid"],
        ["rheinland"] = ["koeln", "duesseldorf", "bonn", "neuss", "leverkusen", "moenchengladbach", "krefeld", "aachen"],
    };

    public static string Norm(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Trim().ToLowerInvariant())
        {
            switch (ch)
            {
                case 'ä': sb.Append("ae"); break;
                case 'ö': sb.Append("oe"); break;
                case 'ü': sb.Append("ue"); break;
                case 'ß': sb.Append("ss"); break;
                case '´' or '\'' or '’' or '`' or '.': break;
                default: sb.Append(ch); break;
            }
        }
        return Leer().Replace(sb.ToString(), " ").Trim();
    }

    private async Task LadenAsync()
    {
        if (_orte is not null) return;
        await _lock.WaitAsync();
        try
        {
            if (_orte is not null) return;
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
            var zeilen = await db.Database
                .SqlQueryRaw<PlzZeile>("""SELECT "Plz", "Ort", "Kreis", "Bundesland", "Breite"::float8 AS "Breite", "Laenge"::float8 AS "Laenge" FROM ref."Postleitzahl" """)
                .ToListAsync();

            var orte = new Dictionary<string, OrtInfo>();
            var plz = new Dictionary<string, OrtInfo>();
            var kreise = new Dictionary<string, string>();
            var laender = new Dictionary<string, string>();
            foreach (var z in zeilen.Where(z => !string.IsNullOrWhiteSpace(z.Ort)))
            {
                var info = new OrtInfo(z.Ort!, z.Kreis, z.Bundesland, z.Breite, z.Laenge);
                plz[z.Plz] = info;
                var k = Norm(z.Ort!);
                if (!orte.TryGetValue(k, out var alt) || alt.Breite is null) orte[k] = info;
                if (!string.IsNullOrWhiteSpace(z.Kreis)) kreise.TryAdd(Norm(z.Kreis), z.Kreis);
                if (!string.IsNullOrWhiteSpace(z.Bundesland)) laender.TryAdd(Norm(z.Bundesland), z.Bundesland);
            }
            _plz = plz;
            _kreise = kreise;
            _laender = laender;
            _ortSchluessel = [.. orte.Keys.OrderBy(k => k.Length)];
            _orte = orte;
        }
        finally { _lock.Release(); }
    }

    /// <summary>Lage eines Objekts (über PLZ, sonst Ortsname).</summary>
    public async Task<OrtInfo?> LageAsync(Objekt o)
    {
        await LadenAsync();
        if (!string.IsNullOrWhiteSpace(o.Plz) && _plz!.TryGetValue(o.Plz.Trim(), out var p))
            return o.Breite is not null ? p with { Breite = (double)o.Breite, Laenge = (double?)o.Laenge } : p;
        if (!string.IsNullOrWhiteSpace(o.Ort)) return FindeOrt(Norm(o.Ort));
        return null;
    }

    /// <summary>Zerlegt die Ortsangaben eines Suchprofils in aufgelöste Begriffe.</summary>
    public async Task<List<OrtsBegriff>> BegriffeAsync(Suchprofil s)
    {
        await LadenAsync();
        var liste = new List<OrtsBegriff>();
        var texte = new List<string>();
        if (!string.IsNullOrWhiteSpace(s.Orte)) texte.AddRange(s.Orte.Split([',', ';', '/', '+', '\n'], StringSplitOptions.RemoveEmptyEntries));
        if (!string.IsNullOrWhiteSpace(s.Regionen)) texte.AddRange(s.Regionen.Split([',', ';', '/', '\n'], StringSplitOptions.RemoveEmptyEntries));

        if (!string.IsNullOrWhiteSpace(s.RadiusOrt) && FindeOrt(Norm(s.RadiusOrt)) is { } zentrum)
            liste.Add(new OrtsBegriff(s.RadiusOrt.Trim(), OrtsArt.Ort, Norm(zentrum.Ort), zentrum, s.RadiusKm, null));

        foreach (var roh in texte)
        {
            var text = roh.Trim();
            if (text.Length < 2) continue;
            int? radius = null;
            var m = RadiusUm().Match(text);           // "100 km um Korschenbroich"
            if (m.Success) { radius = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); text = m.Groups[2].Value; }
            var z = ZahlAmEnde().Match(text);          // "Düsseldorf20"
            if (z.Success) { radius ??= int.Parse(z.Groups[2].Value, CultureInfo.InvariantCulture); text = z.Groups[1].Value; }
            if (Aufloesen(text, radius ?? s.RadiusKm) is { } b) liste.Add(b);
        }
        return liste.DistinctBy(b => (b.Art, b.Schluessel)).ToList();
    }

    /// <summary>false = das Matching kann mit der Angabe nichts anfangen (Schreibfehler, Stadtteil).</summary>
    public async Task<bool> KenntAsync(string text) => (await BegriffeAsync(new Suchprofil { Orte = text })).Count > 0;

    /// <summary>Vorschläge beim Tippen: Bundesweit, Regionen, Bundesländer, Orte (auch über Postleitzahl und Kurzform).</summary>
    public async Task<List<(string Name, string Zusatz)>> VorschlaegeAsync(string eingabe, int max = 10)
    {
        await LadenAsync();
        var n = Norm(eingabe);
        var liste = new List<(string, string)>();
        if (n.Length < 2) return liste;
        if (n.Length == 5 && n.All(char.IsAsciiDigit))
        {
            if (_plz!.TryGetValue(n, out var p)) liste.Add((p.Ort, p.Bundesland ?? ""));
            return liste;
        }
        var kurz = Kurzformen.GetValueOrDefault(n);
        bool beginnt(string k) => k == kurz || k.StartsWith(n, StringComparison.Ordinal);
        if (Bundesweit.Any(beginnt)) liste.Add(("Bundesweit", Sprache.T("Ganz Deutschland, ohne Umkreis")));
        foreach (var r in Regionen.Keys.Where(beginnt))
            liste.Add((CultureInfo.InvariantCulture.TextInfo.ToTitleCase(r), Sprache.TF("Region mit {0} Städten", Regionen[r].Length)));
        liste.AddRange(_laender!.Where(l => beginnt(l.Key)).Select(l => (l.Value, Sprache.T("Bundesland"))));

        // Trennzeichen im Namen (Elmenhorst/Lichtenhagen) würden beim Speichern zwei Orte ergeben.
        var orte = _ortSchluessel!.Where(k => !_laender!.ContainsKey(k) && !k.Contains('/'));
        var treffer = orte.Where(beginnt).OrderByDescending(k => k == kurz || k == n)
            .Concat(orte.Where(k => k.Contains(" " + n, StringComparison.Ordinal) || k.Contains("-" + n, StringComparison.Ordinal))).Distinct().Take(max).ToList();
        if (liste.Count == 0 && treffer.Count == 0 && FindeOrt(n) is { } nah) treffer.Add(Norm(nah.Ort));
        liste.AddRange(treffer.Select(k => (_orte![k].Ort, _orte[k].Bundesland ?? "")));
        return liste.Take(max).ToList();
    }

    private OrtsBegriff? Aufloesen(string text, int? radius)
    {
        var n = Norm(text);
        if (Kurzformen.TryGetValue(n, out var lang)) n = lang;
        if (Bundesweit.Contains(n)) return new OrtsBegriff(text, OrtsArt.Bundesweit, "de", null, null, null);
        if (Regionen.TryGetValue(n, out var regionOrte))
            return new OrtsBegriff(text, OrtsArt.Region, n, null, null, [.. regionOrte]);
        if (_laender!.ContainsKey(n)) return new OrtsBegriff(text, OrtsArt.Bundesland, n, null, null, null);
        if (FindeOrt(n) is { } ort) return new OrtsBegriff(text, OrtsArt.Ort, Norm(ort.Ort), ort, radius, null);
        if (_kreise!.ContainsKey(n)) return new OrtsBegriff(text, OrtsArt.Kreis, n, null, null, null);
        return null;
    }

    private OrtInfo? FindeOrt(string n)
    {
        if (n.Length < 2) return null;
        if (Kurzformen.TryGetValue(n, out var lang)) n = lang;
        if (_orte!.TryGetValue(n, out var info)) return info;
        if (n.Length < 4) return null;
        // "Frankfurt" → "frankfurt am main"; "Dortm" → "dortmund" (kürzester passender Name)
        var praefix = _ortSchluessel!.FirstOrDefault(k => k.StartsWith(n, StringComparison.Ordinal));
        if (praefix is not null) return _orte[praefix];
        // Tippfehler ("Dorrtmund", "Heligenhaus"): Distanz ≤ 1 bei ähnlicher Länge
        if (n.Length >= 5)
        {
            var nah = _ortSchluessel!.Where(k => Math.Abs(k.Length - n.Length) <= 1 && k[0] == n[0])
                .FirstOrDefault(k => Levenshtein(k, n) <= 1);
            if (nah is not null) return _orte[nah];
        }
        return null;
    }

    public static double? DistanzKm(OrtInfo? a, OrtInfo? b)
    {
        if (a?.Breite is null || a.Laenge is null || b?.Breite is null || b.Laenge is null) return null;
        const double r = 6371;
        double rad(double g) => g * Math.PI / 180;
        var dLat = rad(b.Breite.Value - a.Breite.Value);
        var dLon = rad(b.Laenge.Value - a.Laenge.Value);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(rad(a.Breite.Value)) * Math.Cos(rad(b.Breite.Value)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * r * Math.Asin(Math.Sqrt(h));
    }

    private static int Levenshtein(string a, string b)
    {
        var d = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) d[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var prev = d[0]; d[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var tmp = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1));
                prev = tmp;
            }
        }
        return d[b.Length];
    }

    private sealed class PlzZeile
    {
        public string Plz { get; set; } = "";
        public string? Ort { get; set; }
        public string? Kreis { get; set; }
        public string? Bundesland { get; set; }
        public double? Breite { get; set; }
        public double? Laenge { get; set; }
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Leer();
    [GeneratedRegex(@"^\s*(\d{1,3})\s*km\s+(?:um|rund um|im umkreis von)\s+(.+)$", RegexOptions.IgnoreCase)] private static partial Regex RadiusUm();
    [GeneratedRegex(@"^(\D+?)\s*(\d{1,3})$")] private static partial Regex ZahlAmEnde();
}
