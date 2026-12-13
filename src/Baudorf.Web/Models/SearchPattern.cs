namespace Baudorf.Web.Models;

/// <summary>Hilfen für Textsuche in der Datenbank (PostgreSQL ILIKE).</summary>
public static class SearchPattern
{
    /// <summary>
    /// "Enthält"-Muster für ILIKE: Platzhalter aus der Nutzereingabe (%, _ und \) werden
    /// maskiert, damit z. B. "50%" wörtlich gesucht wird. Backslash ist der Standard-Escape von ILIKE.
    /// </summary>
    public static string Contains(string input) =>
        "%" + input.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
}
