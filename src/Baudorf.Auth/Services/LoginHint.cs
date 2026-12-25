using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Baudorf.Auth.Services;

/// <summary>
/// Liest den OIDC-Parameter login_hint aus einer lokalen Rücksprung-URL (/connect/authorize?...).
/// Eine Anwendung (z. B. Property Care bei einer Einladung) kann so die E-Mail-Adresse vorbelegen.
/// Nur ein Vorschlag: angemeldet wird weiterhin erst nach bestätigtem Code.
/// </summary>
public static class LoginHint
{
    public static string? Aus(IUrlHelper url, string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || !url.IsLocalUrl(returnUrl)) return null;
        var q = returnUrl.IndexOf('?');
        if (q < 0) return null;
        var query = QueryHelpers.ParseQuery(returnUrl[q..]);
        var hint = query.TryGetValue("login_hint", out var h) ? h.ToString().Trim() : null;
        return !string.IsNullOrEmpty(hint) && hint.Length <= 200 && new EmailAddressAttribute().IsValid(hint) ? hint : null;
    }
}
