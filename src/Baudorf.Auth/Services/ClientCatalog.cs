namespace Baudorf.Auth.Services;

/// <summary>
/// Eine an Baudorf ID angebundene Anwendung (OIDC-Client). Wird aus der Konfiguration
/// ("Clients") gelesen und beim Start in die OpenIddict-Tabellen synchronisiert.
/// </summary>
public class ClientApp
{
    public string ClientId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Kurzname für Rollen-Chips im Adminbereich (z. B. "Web", "CRM", "PC").</summary>
    public string? Kurzname { get; set; }
    public string Kurz => string.IsNullOrWhiteSpace(Kurzname) ? DisplayName : Kurzname;

    /// <summary>Startseite der Anwendung (Link im Baudorf-ID-Konto).</summary>
    public string? Url { get; set; }

    /// <summary>Geheimnis des (vertraulichen) Clients — NUR in appsettings.Production.json / Secrets.</summary>
    public string? ClientSecret { get; set; }

    public List<string> RedirectUris { get; set; } = [];
    public List<string> PostLogoutRedirectUris { get; set; } = [];

    /// <summary>Front-Channel-Logout der Anwendung (z. B. https://baudorf.de/signout-oidc).</summary>
    public string? FrontChannelLogoutUri { get; set; }

    /// <summary>Rollen, die in dieser Anwendung vergeben werden können.</summary>
    public List<string> Roles { get; set; } = [];

    /// <summary>Rolle, die ein Konto beim ersten Zugriff automatisch erhält (z. B. Investor).</summary>
    public string? DefaultRole { get; set; }

    /// <summary>True → Zugriff nur mit mindestens einer zugewiesenen Rolle (z. B. CRM).</summary>
    public bool RequireRole { get; set; }

    /// <summary>
    /// Die Rollen kommen von dieser anderen Anwendung (z. B. nutzt die Android-App die Rollen des CRM).
    /// So muss niemand eine Rolle doppelt vergeben.
    /// </summary>
    public string? RollenVon { get; set; }
    public string RollenClientId => string.IsNullOrWhiteSpace(RollenVon) ? ClientId : RollenVon;

    /// <summary>Empfänger (aud) des Zugriffstokens, wenn die Anwendung damit eine API aufruft (z. B. "crm-api").</summary>
    public string? ApiEmpfaenger { get; set; }
}

public class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>Rollen (in irgendeiner Anwendung), für die Zwei-Faktor-Authentifizierung Pflicht ist.</summary>
    public List<string> TwoFactorRequiredRoles { get; set; } = ["Admin"];
}

public interface IClientCatalog
{
    /// <summary>Portale mit eigenen Rollen (Abschnitt "Clients"): Anzeige und Rollenvergabe.</summary>
    IReadOnlyList<ClientApp> All { get; }

    /// <summary>Installierte Apps ohne eigene Rollen (Abschnitt "MobileClients"): öffentliche Clients mit PKCE.</summary>
    IReadOnlyList<ClientApp> Mobile { get; }

    /// <summary>Portal oder App mit dieser ClientId.</summary>
    ClientApp? Find(string? clientId);

    /// <summary>Scopes, die sich diese Anwendung ohne Benutzer holen darf (Abschnitt "Maschinen").</summary>
    IReadOnlyList<string> MaschinenScopes(string clientId);
}

/// <summary>Zugriffe von Anwendung zu Anwendung (client_credentials), ohne angemeldete Person.</summary>
public static class Maschinenzugang
{
    /// <summary>Formulare der Websites im CRM ablegen. Erlaubt nur das Anlegen, kein Lesen.</summary>
    public const string CrmEingang = "crm.eingang";

    /// <summary>Scope → Empfänger (aud) des Zugriffstokens.</summary>
    public static readonly IReadOnlyDictionary<string, string> Empfaenger =
        new Dictionary<string, string>(StringComparer.Ordinal) { [CrmEingang] = "crm-eingang" };
}

public class ClientCatalog : IClientCatalog
{
    private readonly List<ClientApp> _clients;
    private readonly List<ClientApp> _mobile;
    private readonly Dictionary<string, List<string>> _maschinen;

    public ClientCatalog(IConfiguration configuration)
    {
        _clients = configuration.GetSection("Clients").Get<List<ClientApp>>() ?? [];
        _mobile = configuration.GetSection("MobileClients").Get<List<ClientApp>>() ?? [];
        var dup = _clients.Concat(_mobile).GroupBy(c => c.ClientId, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null)
            throw new InvalidOperationException($"Client '{dup.Key}' ist mehrfach konfiguriert.");
        foreach (var app in _mobile)
        {
            if (!string.IsNullOrWhiteSpace(app.ClientSecret))
                throw new InvalidOperationException($"MobileClients: '{app.ClientId}' darf kein Geheimnis haben.");
            if (_clients.All(c => c.ClientId != app.RollenVon))
                throw new InvalidOperationException($"MobileClients: '{app.ClientId}' braucht RollenVon mit einer Anwendung aus Clients.");
        }

        _maschinen = configuration.GetSection("Maschinen").Get<Dictionary<string, List<string>>>() ?? [];
        var fremd = _maschinen.Keys.FirstOrDefault(s => !Maschinenzugang.Empfaenger.ContainsKey(s));
        if (fremd is not null) throw new InvalidOperationException($"Maschinen: unbekannter Scope '{fremd}'.");
    }

    public IReadOnlyList<ClientApp> All => _clients;

    public IReadOnlyList<ClientApp> Mobile => _mobile;

    public ClientApp? Find(string? clientId) =>
        clientId is null ? null : _clients.Concat(_mobile).FirstOrDefault(c => c.ClientId == clientId);

    public IReadOnlyList<string> MaschinenScopes(string clientId) =>
        _maschinen.Where(m => m.Value.Contains(clientId, StringComparer.Ordinal)).Select(m => m.Key).ToList();
}

public static class ClientCatalogExtensions
{
    /// <summary>Anwendung, zu der eine lokale returnUrl (/connect/authorize?client_id=…) zurückführt.</summary>
    public static ClientApp? FromReturnUrl(this IClientCatalog catalog, string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || !returnUrl.StartsWith("/connect/authorize", StringComparison.OrdinalIgnoreCase))
            return null;
        var q = returnUrl.IndexOf('?');
        if (q < 0) return null;
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(returnUrl[q..]);
        return query.TryGetValue("client_id", out var id) ? catalog.Find(id.ToString()) : null;
    }
}
