using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Baudorf.Crm.Controllers;

public class KontoController(IConfiguration config) : CrmController
{
    [AllowAnonymous, HttpGet("/konto/anmelden")]
    public IActionResult Anmelden(string? returnUrl) =>
        Challenge(new AuthenticationProperties { RedirectUri = Url.IsLocalUrl(returnUrl) ? returnUrl : "/" },
            OpenIdConnectDefaults.AuthenticationScheme);

    /// <summary>Abmelden hier UND bei Baudorf ID (beendet die Sitzung auf allen Baudorf-Seiten).</summary>
    [AllowAnonymous, HttpPost("/konto/abmelden")]
    public IActionResult Abmelden() =>
        SignOut(new AuthenticationProperties { RedirectUri = "/konto/abgemeldet" },
            CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme);

    [AllowAnonymous, HttpGet("/konto/abgemeldet")]
    public IActionResult Abgemeldet() => User.Identity?.IsAuthenticated == true ? Redirect("/") : View();

    /// <summary>Angemeldet, aber ohne CRM-Rolle (z. B. Rolle in Baudorf ID entzogen).</summary>
    [AllowAnonymous, HttpGet("/konto/kein-zugang")]
    public IActionResult KeinZugang() => View();

    [AllowAnonymous, HttpGet("/konto/fehler")]
    public IActionResult AnmeldeFehler() => View();

    [AllowAnonymous, HttpGet("/konto")]
    public IActionResult Konto() =>
        Redirect((config["BaudorfId:Authority"] ?? "https://auth.baudorf.de").TrimEnd('/') + "/Account/Manage");

    [AllowAnonymous, Route("/fehler")]
    public IActionResult Fehlerseite(int? code)
    {
        var ex = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        ViewBag.Code = code ?? (ex is null ? 404 : 500);
        Response.StatusCode = ViewBag.Code;
        return View("Fehler");
    }
}
