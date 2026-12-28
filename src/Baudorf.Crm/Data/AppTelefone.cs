namespace Baudorf.Crm.Data;

/// <summary>Telefon, das mit einem Code aus dem CRM für eine Person freigeschaltet wurde.</summary>
public class AppTelefon
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string SchluesselHash { get; set; } = "";
    public string Modell { get; set; } = "";
    public string Android { get; set; } = "";
    public string Version { get; set; } = "";
    public int VersionCode { get; set; }
    /// <summary>Benachrichtigungen erlaubt; null, solange die App es nicht gemeldet hat.</summary>
    public bool? Mitteilungen { get; set; }
    /// <summary>Aufnahmen, die noch auf dem Telefon liegen.</summary>
    public int Wartend { get; set; }
    public bool Gesperrt { get; set; }
    public bool Abgemeldet { get; set; }
    public DateTime FreigeschaltetAm { get; set; }
    public string FreigeschaltetVon { get; set; } = "";
    public DateTime GesehenAm { get; set; }
}

public class AppCode
{
    public int Id { get; set; }
    public string CodeHash { get; set; } = "";
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime ErstelltAm { get; set; }
    public string ErstelltVon { get; set; } = "";
    public DateTime GueltigBis { get; set; }
    public DateTime? BenutztAm { get; set; }
    public int? TelefonId { get; set; }
}

public class AppEreignis
{
    public long Id { get; set; }
    public DateTime Zeitpunkt { get; set; }
    public string Art { get; set; } = "";
    public string? Email { get; set; }
    public string? Name { get; set; }
    public string? Von { get; set; }
    public int? TelefonId { get; set; }
    public string? Modell { get; set; }
    public string? Version { get; set; }
}

public class AppVersion
{
    public int Id { get; set; }
    public int Code { get; set; }
    public string Name { get; set; } = "";
    public string Datei { get; set; } = "";
    public long Groesse { get; set; }
    public string Sha256 { get; set; } = "";
    public string NeuDe { get; set; } = "";
    public string NeuEn { get; set; } = "";
    public DateTime VeroeffentlichtAm { get; set; }
}

public class AppEinstellung
{
    public int Id { get; set; }
    public int MindestCode { get; set; }
    public bool Anbieten { get; set; }
    public bool NurMitCode { get; set; }
}
