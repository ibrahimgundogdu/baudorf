using System.Security.Cryptography;
using System.Text;
using Baudorf.Auth.Data;
using Baudorf.Shared.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Baudorf.Auth.Services;

public enum StartStatus { Sent, TooSoon, Throttled, SendFailed }

public record StartResult(StartStatus Status, Guid ChallengeId = default, int WaitSeconds = 0);

public enum VerifyStatus { Ok, Invalid, Expired, TooManyAttempts, LockedOut }

public record VerifyResult(VerifyStatus Status, BaudorfUser? User = null, int RemainingAttempts = 0);

/// <summary>Formulardaten einer Registrierung, die bis zur Code-Bestätigung zwischengespeichert werden.</summary>
public record RegistrationData(string? Vorname, string? Nachname, DateTimeOffset DatenschutzAkzeptiertAm);

/// <summary>
/// Passwortlose Anmeldung: versendet 6-stellige Einmal-Codes per E-Mail und prüft sie.
/// <para>Schutzmaßnahmen: Code nur als Hash gespeichert · 10 Min. gültig · max. 5 Versuche je Code ·
/// Fehlversuche zählen zusätzlich auf die Konto-Sperre (Identity-Lockout) · max. 3 Codes je Adresse
/// in 10 Min. · 60 s Wartezeit zwischen zwei Codes · Antwort für unbekannte Adressen identisch
/// (keine Konto-Ermittlung möglich).</para>
/// </summary>
public class EmailLoginService(
    AuthDbContext db,
    UserManager<BaudorfUser> userManager,
    IEmailService email,
    AuthMailTemplates mails,
    ILogger<EmailLoginService> logger)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    public const int MaxAttempts = 5;
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ThrottleWindow = TimeSpan.FromMinutes(10);
    private const int MaxCodesPerWindow = 3;

    public static string Normalize(string email) => email.Trim().ToLowerInvariant();

    /// <summary>Neuen Code erzeugen und versenden (Anmeldung oder Registrierung).</summary>
    public async Task<StartResult> StartAsync(string rawEmail, string? ip, RegistrationData? registration = null,
        CancellationToken ct = default)
    {
        var address = Normalize(rawEmail);
        var now = DateTimeOffset.UtcNow;

        var recent = await db.EmailLoginCodes
            .Where(c => c.Email == address && c.CreatedAt > now - ThrottleWindow)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => c.CreatedAt)
            .ToListAsync(ct);

        if (recent.Count > 0 && now - recent[0] < ResendCooldown)
            return new StartResult(StartStatus.TooSoon, WaitSeconds: (int)Math.Ceiling((ResendCooldown - (now - recent[0])).TotalSeconds));
        if (recent.Count >= MaxCodesPerWindow)
            return new StartResult(StartStatus.Throttled);

        var user = await userManager.FindByEmailAsync(address);
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

        var challenge = new EmailLoginCode
        {
            Email = address,
            UserId = user?.Id,
            ExpiresAt = now + CodeLifetime,
            IpAdresse = ip,
            IsRegistration = registration is not null && user is null,
            Vorname = registration?.Vorname,
            Nachname = registration?.Nachname,
            DatenschutzAkzeptiertAm = registration?.DatenschutzAkzeptiertAm
        };
        challenge.CodeHash = Hash(challenge.Id, code);
        db.EmailLoginCodes.Add(challenge);

        // Alte, abgelaufene Challenges nebenbei aufräumen (Datenminimierung).
        await db.EmailLoginCodes.Where(c => c.ExpiresAt < now.AddDays(-1)).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);

        try
        {
            if (user is not null)
            {
                if (await userManager.IsLockedOutAsync(user))
                    logger.LogWarning("Code-Anforderung für gesperrtes Konto {UserId}, kein Versand.", user.Id);
                else
                    await email.SendAsync(address, Sprache.T($"{code} ist Ihr Baudorf-ID-Code", $"{code} is your Baudorf ID code"),
                        mails.LoginCode(code, user.Vorname, isRegistration: false), ct);
            }
            else if (challenge.IsRegistration)
            {
                await email.SendAsync(address, Sprache.T($"{code} ist Ihr Baudorf-ID-Code", $"{code} is your Baudorf ID code"),
                    mails.LoginCode(code, registration!.Vorname, isRegistration: true), ct);
            }
            else
            {
                // Unbekannte Adresse: kein Code, sondern Hinweis + Registrierungslink.
                await email.SendAsync(address, Sprache.T("Ihre Anmeldung bei Baudorf ID", "Your Baudorf ID sign-in"), mails.NoAccount(), ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Versand des Anmeldecodes an {Email} fehlgeschlagen.", address);
            return new StartResult(StartStatus.SendFailed);
        }

        return new StartResult(StartStatus.Sent, challenge.Id);
    }

    /// <summary>Neuen Code für dieselbe Adresse senden (übernimmt ggf. die Registrierungsdaten).</summary>
    public async Task<StartResult> ResendAsync(Guid previousChallengeId, string? ip, CancellationToken ct = default)
    {
        var prev = await db.EmailLoginCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == previousChallengeId, ct);
        if (prev is null) return new StartResult(StartStatus.SendFailed);
        var registration = prev.IsRegistration
            ? new RegistrationData(prev.Vorname, prev.Nachname, prev.DatenschutzAkzeptiertAm ?? DateTimeOffset.UtcNow)
            : null;
        return await StartAsync(prev.Email, ip, registration, ct);
    }

    /// <summary>Sekunden bis ein neuer Code angefordert werden darf (für den Countdown).</summary>
    public async Task<int> SecondsUntilResendAsync(string email, CancellationToken ct = default)
    {
        var address = Normalize(email);
        var last = await db.EmailLoginCodes.Where(c => c.Email == address)
            .OrderByDescending(c => c.CreatedAt).Select(c => (DateTimeOffset?)c.CreatedAt).FirstOrDefaultAsync(ct);
        if (last is null) return 0;
        var left = ResendCooldown - (DateTimeOffset.UtcNow - last.Value);
        return left > TimeSpan.Zero ? (int)Math.Ceiling(left.TotalSeconds) : 0;
    }

    /// <summary>Code prüfen. Bei Erfolg wird die Challenge verbraucht und — bei einer
    /// Registrierung — das Konto angelegt. E-Mail gilt danach als bestätigt.</summary>
    public async Task<VerifyResult> VerifyAsync(Guid challengeId, string rawCode, CancellationToken ct = default)
    {
        var challenge = await db.EmailLoginCodes.FirstOrDefaultAsync(c => c.Id == challengeId, ct);
        var now = DateTimeOffset.UtcNow;
        if (challenge is null || challenge.ConsumedAt is not null || challenge.ExpiresAt < now)
            return new VerifyResult(VerifyStatus.Expired);
        if (challenge.Attempts >= MaxAttempts)
            return new VerifyResult(VerifyStatus.TooManyAttempts);

        var user = challenge.UserId is null ? null : await userManager.FindByIdAsync(challenge.UserId);
        if (user is not null && await userManager.IsLockedOutAsync(user))
            return new VerifyResult(VerifyStatus.LockedOut);

        var code = new string(rawCode.Where(char.IsDigit).ToArray());
        var valid = code.Length == 6 && (user is not null || challenge.IsRegistration) &&
                    CryptographicOperations.FixedTimeEquals(
                        Encoding.ASCII.GetBytes(Hash(challenge.Id, code)),
                        Encoding.ASCII.GetBytes(challenge.CodeHash));

        if (!valid)
        {
            challenge.Attempts++;
            await db.SaveChangesAsync(ct);
            if (user is not null)
            {
                await userManager.AccessFailedAsync(user);
                if (await userManager.IsLockedOutAsync(user)) return new VerifyResult(VerifyStatus.LockedOut);
            }
            var remaining = MaxAttempts - challenge.Attempts;
            return remaining <= 0
                ? new VerifyResult(VerifyStatus.TooManyAttempts)
                : new VerifyResult(VerifyStatus.Invalid, RemainingAttempts: remaining);
        }

        challenge.ConsumedAt = now;
        await db.SaveChangesAsync(ct);

        if (user is null)
        {
            // Registrierung abschließen — oder, falls die Adresse inzwischen registriert wurde, anmelden.
            user = await userManager.FindByEmailAsync(challenge.Email);
            if (user is null)
            {
                user = new BaudorfUser
                {
                    UserName = challenge.Email,
                    Email = challenge.Email,
                    EmailConfirmed = true,
                    Vorname = challenge.Vorname,
                    Nachname = challenge.Nachname,
                    DatenschutzAkzeptiertAm = challenge.DatenschutzAkzeptiertAm
                };
                var created = await userManager.CreateAsync(user);
                if (!created.Succeeded)
                {
                    logger.LogError("Registrierung {Email} fehlgeschlagen: {Errors}", challenge.Email,
                        string.Join("; ", created.Errors.Select(e => e.Description)));
                    return new VerifyResult(VerifyStatus.Expired);
                }
                logger.LogInformation("Neues Konto {UserId} per E-Mail-Bestätigung angelegt.", user.Id);
            }
        }
        else if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true; // Besitz der Adresse ist durch den Code nachgewiesen.
            await userManager.UpdateAsync(user);
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return new VerifyResult(VerifyStatus.Ok, user);
    }

    private static string Hash(Guid id, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{id:N}:{code}")));
}
