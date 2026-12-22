using System.Text;
using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Identity;
using QRCoder;

namespace Baudorf.Auth.Services;

/// <summary>Schlüssel + QR-Code für die Einrichtung einer Authenticator-App (TOTP).</summary>
public class AuthenticatorSetup(UserManager<BaudorfUser> userManager)
{
    // So erscheint der Eintrag in Google/Microsoft Authenticator.
    private const string Issuer = "Baudorf ID";

    public record Data(string SharedKey, string QrSvg);

    public async Task<Data> GetAsync(BaudorfUser user)
    {
        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await userManager.ResetAuthenticatorKeyAsync(user);
            key = await userManager.GetAuthenticatorKeyAsync(user);
        }

        var uri = $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(user.Email ?? user.Id)}" +
                  $"?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6";

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        var svg = new SvgQRCode(data).GetGraphic(6, "#181614", "#FDFCFA", drawQuietZones: false);

        return new Data(FormatKey(key!), svg);
    }

    public async Task<bool> VerifyAsync(BaudorfUser user, string code) =>
        await userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider,
            new string(code.Where(char.IsDigit).ToArray()));

    private static string FormatKey(string key)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(key.AsSpan(i, Math.Min(4, key.Length - i)));
        }
        return sb.ToString();
    }
}
