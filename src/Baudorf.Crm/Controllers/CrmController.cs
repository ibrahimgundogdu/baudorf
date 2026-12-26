using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Mvc;

namespace Baudorf.Crm.Controllers;

/// <summary>Gemeinsame Helfer: Rücksprung, Hinweise (TempData), Benutzername.</summary>
[AutoValidateAntiforgeryToken]
public abstract class CrmController : Controller
{
    protected string Ich => User.Anzeigename();

    protected IActionResult Zurueck(string? returnUrl, string fallback) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : LocalRedirect(fallback);

    protected void Hinweis(string text) => TempData["Hinweis"] = Sprache.T(text);
    protected void Fehler(string text) => TempData["Fehler"] = Sprache.T(text);

    protected static string? Leer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
