using Baudorf.PropertyCare.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;

namespace Baudorf.PropertyCare.Controllers;

[Route("konto")]
public class KontoController : Controller
{
    [HttpGet("anmelden")]
    public IActionResult Anmelden(string? r)
    {
        var ziel = Url.IsLocalUrl(r) ? r! : "/kundenbereich";
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(ziel);
        return Challenge(new AuthenticationProperties { RedirectUri = ziel }, OpenIdConnectDefaults.AuthenticationScheme);
    }

    [HttpPost("abmelden")]
    [ValidateAntiForgeryToken]
    public IActionResult Abmelden() =>
        SignOut(new AuthenticationProperties { RedirectUri = "/konto/abgemeldet" },
            CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme);

    [HttpGet("abgemeldet")] public IActionResult Abgemeldet() => View();
    [HttpGet("kein-zugang")] public IActionResult KeinZugang() => View();
    [HttpGet("fehler")] public IActionResult Fehler() => View();

    [HttpGet("sprache/{l}")]
    public IActionResult SpracheWechseln(string l, string? r)
    {
        Response.Cookies.Append(Sprache.CookieName, l == "en" ? "en" : "de", Sprache.Cookie());
        return LocalRedirect(Url.IsLocalUrl(r) ? r! : "/kundenbereich");
    }
}
