using System.Net;
using Microsoft.Extensions.Options;

namespace Baudorf.Auth.Services;

/// <summary>Öffentliche Adressen des Anmeldedienstes (für Links in E-Mails und Seiten).</summary>
public class AuthSiteOptions
{
    public const string SectionName = "Site";

    /// <summary>Basis-URL von Baudorf ID, z. B. https://auth.baudorf.de</summary>
    public string BaseUrl { get; set; } = "https://auth.baudorf.de";

    /// <summary>Hauptseite (Zurück-Link, Impressum, Datenschutz).</summary>
    public string HomeUrl { get; set; } = "https://baudorf.de";

    /// <summary>Ansprechpartner, wenn der Zugang nicht wiederhergestellt werden kann.</summary>
    public string SupportEmail { get; set; } = "andrea.krueger@baudorf.de";

    public string ImpressumUrl => HomeUrl.TrimEnd('/') + "/Legal/Impressum";
    public string DatenschutzUrl => HomeUrl.TrimEnd('/') + "/Legal/Datenschutz";
}

/// <summary>
/// E-Mail-Vorlagen im Baudorf-Stil. Bewusst schlicht (Tabellen-Layout, Inline-Styles),
/// damit sie in Outlook, Gmail und Apple Mail gleich aussehen.
/// </summary>
public class AuthMailTemplates(IOptions<AuthSiteOptions> site)
{
    private AuthSiteOptions S => site.Value;

    private static string T(string de, string en) => Sprache.T(de, en);

    private static string Gruss(string? vorname) => string.IsNullOrWhiteSpace(vorname)
        ? T("Guten Tag,", "Hello,")
        : T($"Guten Tag {Enc(vorname)},", $"Hello {Enc(vorname)},");

    public string LoginCode(string code, string? vorname, bool isRegistration)
    {
        var greeting = Gruss(vorname);
        var intro = isRegistration
            ? T("bitte bestätigen Sie Ihre E-Mail-Adresse mit diesem Code, um Ihr Baudorf-ID-Konto anzulegen:",
                "please confirm your email address with this code to create your Baudorf ID account:")
            : T("Ihr Anmeldecode für Baudorf ID lautet:", "Your Baudorf ID sign-in code is:");
        var digits = $"{code[..3]}&nbsp;{code[3..]}";
        var minuten = EmailLoginService.CodeLifetime.TotalMinutes.ToString("0");
        return Wrap($"""
            <p style="margin:0 0 16px">{greeting}</p>
            <p style="margin:0 0 20px">{intro}</p>
            <p style="margin:0 0 24px;font-size:34px;font-weight:300;letter-spacing:.18em;color:#181614">{digits}</p>
            <p style="margin:0 0 8px;color:#5C5550">{T($"Der Code ist {minuten} Minuten gültig und kann nur einmal verwendet werden.", $"The code is valid for {minuten} minutes and can only be used once.")}</p>
            <p style="margin:0;color:#5C5550">{T("Sie haben keinen Code angefordert? Dann können Sie diese E-Mail ignorieren. Ohne den Code ist keine Anmeldung möglich.", "You did not request a code? Then you can ignore this email. Without the code, no one can sign in.")}</p>
            """);
    }

    public string NoAccount() => Wrap($"""
        <p style="margin:0 0 16px">{T("Guten Tag,", "Hello,")}</p>
        <p style="margin:0 0 20px">{T("für diese E-Mail-Adresse wurde eine Anmeldung bei Baudorf ID angefordert, es besteht jedoch noch kein Konto.", "a sign-in to Baudorf ID was requested for this email address, but no account exists yet.")}</p>
        <p style="margin:0 0 28px"><a href="{S.BaseUrl.TrimEnd('/')}/Account/Register?lang={Sprache.Code}" style="display:inline-block;background:#181614;color:#FDFCFA;text-decoration:none;padding:14px 26px;border-radius:8px;font-size:13px;letter-spacing:.12em;text-transform:uppercase">{T("Konto anlegen", "Create account")}</a></p>
        <p style="margin:0;color:#5C5550">{T("Sie haben nichts angefordert? Dann können Sie diese E-Mail ignorieren.", "You did not request anything? Then you can ignore this email.")}</p>
        """);

    public string Invite(string? vorname, string einladenderName) => Wrap($"""
        <p style="margin:0 0 16px">{Gruss(vorname)}</p>
        <p style="margin:0 0 20px">{T($"{Enc(einladenderName)} hat für Sie einen Zugang bei Baudorf ID eingerichtet: Ihr persönliches Konto für die Anwendungen der Baudorf Immobilien GmbH.", $"{Enc(einladenderName)} has set up Baudorf ID access for you: your personal account for the applications of Baudorf Immobilien GmbH.")}</p>
        <p style="margin:0 0 28px"><a href="{S.BaseUrl.TrimEnd('/')}/Account/Login?lang={Sprache.Code}" style="display:inline-block;background:#181614;color:#FDFCFA;text-decoration:none;padding:14px 26px;border-radius:8px;font-size:13px;letter-spacing:.12em;text-transform:uppercase">{T("Jetzt anmelden", "Sign in now")}</a></p>
        <p style="margin:0;color:#5C5550">{T("Ein Passwort brauchen Sie nicht: Geben Sie einfach diese E-Mail-Adresse ein, und wir senden Ihnen einen Anmeldecode.", "You do not need a password: simply enter this email address and we will send you a sign-in code.")}</p>
        """);

    private string Wrap(string inner) => $"""
        <!doctype html><html lang="{Sprache.Code}"><body style="margin:0;padding:0;background:#F5F2EC">
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#F5F2EC;padding:40px 16px">
          <tr><td align="center">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:520px;background:#FDFCFA;border:1px solid #DDD6CA;border-radius:12px">
              <tr><td style="padding:32px 36px 8px;font-family:'Helvetica Neue',Helvetica,Arial,sans-serif">
                <span style="font-size:15px;letter-spacing:.32em;color:#181614">BAUDORF</span>
                <span style="font-size:11px;letter-spacing:.24em;color:#96773A;font-weight:600">&nbsp;&nbsp;ID</span>
                <div style="width:28px;height:1px;background:#C4A46B;margin:18px 0 8px"></div>
              </td></tr>
              <tr><td style="padding:8px 36px 32px;font-family:'Helvetica Neue',Helvetica,Arial,sans-serif;font-size:15px;line-height:1.6;color:#181614">
                {inner}
              </td></tr>
            </table>
            <p style="font-family:'Helvetica Neue',Helvetica,Arial,sans-serif;font-size:12px;color:#5C5550;margin:20px 0 0">
              Baudorf Immobilien GmbH · Velbert ·
              <a href="{S.ImpressumUrl}" style="color:#5C5550">{T("Impressum", "Legal notice")}</a> ·
              <a href="{S.DatenschutzUrl}" style="color:#5C5550">{T("Datenschutz", "Privacy")}</a>
            </p>
          </td></tr>
        </table></body></html>
        """;

    private static string Enc(string s) => WebUtility.HtmlEncode(s);
}
