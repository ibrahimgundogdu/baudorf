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
}

public class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>Rollen (in irgendeiner Anwendung), für die Zwei-Faktor-Authentifizierung Pflicht ist.</summary>
    public List<string> TwoFactorRequiredRoles { get; set; } = ["Admin"];
}

public interface IClientCatalog
{
    IReadOnlyList<ClientApp> All { get; }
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
    private readonly Dictionary<string, List<string>> _maschinen;

    public ClientCatalog(IConfiguration configuration)
    {
        _clients = configuration.GetSection("Clients").Get<List<ClientApp>>() ?? [];
        var dup = _clients.GroupBy(c => c.ClientId, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null)
            throw new InvalidOperationException($"Client '{dup.Key}' ist mehrfach konfiguriert.");

        _maschinen = configuration.GetSection("Maschinen").Get<Dictionary<string, List<string>>>() ?? [];
        var fremd = _maschinen.Keys.FirstOrDefault(s => !Maschinenzugang.Empfaenger.ContainsKey(s));
        if (fremd is not null) throw new InvalidOperationException($"Maschinen: unbekannter Scope '{fremd}'.");
    }

    public IReadOnlyList<ClientApp> All => _clients;

    public ClientApp? Find(string? clientId) =>
        clientId is null ? null : _clients.FirstOrDefault(c => c.ClientId == clientId);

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
