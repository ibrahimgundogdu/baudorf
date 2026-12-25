namespace Baudorf.Auth.Services;

/// <summary>Grobe, lesbare Gerätebeschreibung aus dem User-Agent ("Chrome · Windows").</summary>
public static class UserAgentInfo
{
    public static string Describe(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return Sprache.T("Unbekanntes Gerät", "Unknown device");

        var browser =
            ua.Contains("Edg/") ? "Edge" :
            ua.Contains("OPR/") ? "Opera" :
            ua.Contains("Firefox/") ? "Firefox" :
            ua.Contains("Chrome/") || ua.Contains("CriOS/") ? "Chrome" :
            ua.Contains("Safari/") ? "Safari" : "Browser";

        var os =
            ua.Contains("iPhone") ? "iPhone" :
            ua.Contains("iPad") ? "iPad" :
            ua.Contains("Android") ? "Android" :
            ua.Contains("Windows") ? "Windows" :
            ua.Contains("Mac OS X") || ua.Contains("Macintosh") ? "macOS" :
            ua.Contains("Linux") ? "Linux" : Sprache.T("Unbekannt", "Unknown");

        return $"{browser} · {os}";
    }

    public static bool IsMobile(string device) =>
        device.EndsWith("iPhone") || device.EndsWith("Android") || device.EndsWith("iPad");
}
