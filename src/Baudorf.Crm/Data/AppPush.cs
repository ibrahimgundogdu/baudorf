namespace Baudorf.Crm.Data;

/// <summary>Telefon mit der Android-App und seine Einstellungen für Benachrichtigungen.</summary>
public class AppGeraet
{
    public int Id { get; set; }
    /// <summary>Adresse des Geräts bei Firebase Cloud Messaging.</summary>
    public string Token { get; set; } = "";
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Stand der letzten Anmeldung, wird bei jedem Start der App erneuert.</summary>
    public bool DarfCare { get; set; }
    public bool Web { get; set; } = true;
    public bool PropertyCare { get; set; } = true;
    public bool Widerrufe { get; set; } = true;
    public bool Morgen { get; set; } = true;
    public bool Aufgaben { get; set; } = true;
    public bool Besuche { get; set; } = true;
    public bool Nachtruhe { get; set; } = true;
    public bool Sonntag { get; set; }
    /// <summary>Tag der letzten Übersicht am Morgen.</summary>
    public DateOnly? MorgenAm { get; set; }
    /// <summary>Freigeschaltetes Telefon. null nur bei der App bis 1.4.0.</summary>
    public int? TelefonId { get; set; }
    public DateTime ErstelltAm { get; set; }
    public DateTime GesehenAm { get; set; }
}

/// <summary>Benachrichtigung in der Liste der App, je Person einmal. Bleibt stehen, wenn sie auf dem Telefon schon weg ist.</summary>
public class AppHinweis
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string Typ { get; set; } = "";
    /// <summary>Nummer der Anfrage oder des Termins.</summary>
    public int? ZielId { get; set; }
    public string Daten { get; set; } = "{}";
    public DateTime ErstelltAm { get; set; }
    public DateTime? GelesenAm { get; set; }
}

/// <summary>Wartende Push-Nachricht. Wird nach dem Senden gelöscht.</summary>
public class AppNachricht
{
    public long Id { get; set; }
    public int GeraetId { get; set; }
    public AppGeraet Geraet { get; set; } = null!;
    public string Typ { get; set; } = "";
    public string Daten { get; set; } = "{}";
    public int Versuche { get; set; }
    public DateTime SendenAb { get; set; }
    public DateTime VerfaelltAm { get; set; }
}
