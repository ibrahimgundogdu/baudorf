using System.Security.Claims;
using System.Text;
using Baudorf.Crm.Data;

namespace Baudorf.Crm.Services;

/// <summary>Schreibt Änderungen in crm.Verlauf (Anzeige als Feld-Diff im Aktivitätsfeed).</summary>
public class VerlaufService(CrmDbContext db, IHttpContextAccessor http)
{
    private string Benutzer => http.HttpContext?.User.Anzeigename() ?? "System";

    public void Protokoll(string entitaet, int id, string aktion, string? details = null) =>
        db.Verlauf.Add(new Verlauf
        {
            Entitaet = entitaet,
            EntitaetId = id,
            Zeitpunkt = Zeit.Jetzt,
            Benutzer = Benutzer,
            Aktion = aktion,
            Details = details
        });

    /// <summary>
    /// Vergleicht Feldwerte vorher/nachher. Ergebnis: eine Zeile je Änderung "Feld\talt\tneu"
    /// (leer = keine Änderung).
    /// </summary>
    public static string? Diff(IEnumerable<(string Feld, object? Alt, object? Neu)> felder)
    {
        var sb = new StringBuilder();
        foreach (var (feld, alt, neu) in felder)
        {
            var a = Text(alt);
            var n = Text(neu);
            if (a == n) continue;
            sb.Append(feld).Append('\t').Append(a).Append('\t').Append(n).Append('\n');
        }
        return sb.Length == 0 ? null : sb.ToString().TrimEnd('\n');
    }

    /// <summary>Zerlegt Details aus <see cref="Diff"/>; ältere Freitexte liefern null.</summary>
    public static List<(string Feld, string Alt, string Neu)>? ParseDiff(string? details)
    {
        if (string.IsNullOrEmpty(details) || !details.Contains('\t')) return null;
        var liste = new List<(string, string, string)>();
        foreach (var zeile in details.Split('\n'))
        {
            var t = zeile.Split('\t');
            if (t.Length != 3) return null;
            liste.Add((t[0], t[1], t[2]));
        }
        return liste;
    }

    private static string Text(object? v) => v switch
    {
        null => "",
        bool b => b ? "Ja" : "Nein",
        decimal d => d.ToString("#,##0.##", Fmt.De),
        DateOnly d => Fmt.Datum(d),
        DateTime d => Fmt.DatumZeit(d),
        string s => s.Trim(),
        _ => v.ToString() ?? ""
    };
}
