namespace Baudorf.Web.Services;

/// <summary>Telefonnummern für Links (tel:, WhatsApp). Website und CRM müssen sie gleich bilden.</summary>
public static class Telefonnummer
{
    /// <summary>
    /// Ziffern mit Landesvorwahl, ohne "+" und ohne die Null danach: "0177 838…", "+49 (0)177 838…"
    /// und "490177838…" werden zu "49177838…". Leer = keine gültige Nummer.
    /// </summary>
    public static string International(string? eingabe)
    {
        var plus = eingabe?.TrimStart().StartsWith('+') == true;
        var z = new string((eingabe ?? "").Where(char.IsAsciiDigit).ToArray());
        if (z.StartsWith("00")) z = z[2..];
        else if (!plus && z.StartsWith('0')) z = "49" + z[1..];
        if (z.StartsWith("490")) z = "49" + z[3..];
        return z.Length is >= 8 and <= 15 && z[0] != '0' ? z : "";
    }
}
