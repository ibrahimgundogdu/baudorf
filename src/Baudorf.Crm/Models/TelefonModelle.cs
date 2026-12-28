using Baudorf.Crm.Data;
using Baudorf.Crm.Services;

namespace Baudorf.Crm.Models;

public class TelefoneVm
{
    public string? Q { get; set; }
    public int Gesamt { get; set; }
    public int Gesperrt { get; set; }
    public List<AppTelefon> Telefone { get; set; } = [];
    public AppVersion? Neueste { get; set; }
    public AppEinstellung Einstellung { get; set; } = new();
}

public class TelefonVm
{
    public AppTelefon T { get; set; } = null!;
    public AppVersion? Neueste { get; set; }
    public AppEinstellung Einstellung { get; set; } = new();
    public List<AppEreignis> Zuletzt { get; set; } = [];
}

public class TelefonNeuVm
{
    public string Adresse { get; set; } = "";
    public string Qr { get; set; } = "";
    public List<Benutzer> Personen { get; set; } = [];
}

public class TelefonAnmeldungenVm
{
    public string? Person { get; set; }
    public string Zeitraum { get; set; } = "";
    public int Seite { get; set; }
    public bool Mehr { get; set; }
    public List<AppEreignis> Zeilen { get; set; } = [];
    public List<(string Email, string Name)> Personen { get; set; } = [];

    public string Link(string? person = null, string? zeitraum = null, int seite = 1) => "/telefone/anmeldungen" + QueryString.Create(new[]
    {
        KeyValuePair.Create<string, string?>("person", person ?? Person), KeyValuePair.Create<string, string?>("zeitraum", zeitraum ?? Zeitraum),
        KeyValuePair.Create<string, string?>("seite", seite > 1 ? seite.ToString() : null),
    }.Where(p => !string.IsNullOrEmpty(p.Value)));
}

public class TelefonVersionenVm
{
    public List<AppVersion> Versionen { get; set; } = [];
    public AppEinstellung Einstellung { get; set; } = new();
    /// <summary>Nummer der Version → (aktive, gesperrte Telefone)</summary>
    public Dictionary<int, (int Aktiv, int Gesperrt)> Telefone { get; set; } = [];
}

public static class TelefonFmt
{
    /// <summary>"Gerade eben", "Heute, 08:15", "Gestern, 18:22", "12.11.2026"</summary>
    public static string Zuletzt(DateTime d) =>
        (Zeit.Jetzt - d).TotalMinutes < 2 ? Sprache.T("Gerade eben")
        : d.Date == Zeit.Jetzt.Date ? $"{Sprache.T("Heute")}, {d:HH:mm}"
        : d.Date == Zeit.Jetzt.Date.AddDays(-1) ? $"{Sprache.T("Gestern")}, {d:HH:mm}" : Fmt.Datum(d);
}
