namespace Baudorf.Web.Services;

/// <summary>Schreibweise der Pfade in Weiterleitungen und 404-Protokoll. Website und CRM müssen sie gleich bilden.</summary>
public static class WebPfad
{
    /// <summary>Klein, mit führendem und ohne abschließenden Schrägstrich. Die Abfrage (?p=1) bleibt dran.</summary>
    public static string Normalisieren(string? pfad)
    {
        if (string.IsNullOrWhiteSpace(pfad)) return "/";
        var p = pfad.Trim().ToLowerInvariant();
        var q = "";
        var qi = p.IndexOf('?');
        if (qi >= 0) { q = p[qi..]; p = p[..qi]; }
        if (!p.StartsWith('/')) p = "/" + p;
        if (p.Length > 1) p = p.TrimEnd('/');
        if (p.Length == 0) p = "/";
        return p + q;
    }
}
