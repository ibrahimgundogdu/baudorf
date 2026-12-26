namespace Baudorf.Crm.Data;

/// <summary>Wer das CRM nutzt (aus Baudorf ID), damit Erinnerungen an die richtige Adresse gehen.</summary>
public class Benutzer
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Sprache { get; set; } = "de";
    public DateTime GesehenAm { get; set; }
}

public class Erinnerung
{
    public int Id { get; set; }
    public int AktivitaetId { get; set; }
    public Aktivitaet Aktivitaet { get; set; } = null!;
    public int MinutenVorher { get; set; }
    public DateTime SendeAm { get; set; }
    /// <summary>Gesetzt, sobald die E-Mail hinausging oder der Zeitpunkt beim Speichern schon vorbei war.</summary>
    public DateTime? GesendetAm { get; set; }
}
