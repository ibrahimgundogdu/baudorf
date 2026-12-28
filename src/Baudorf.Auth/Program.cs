using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Baudorf.Shared.Email;
using Baudorf.Shared.Identity;
using Baudorf.Shared.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// --- Datenbank (PostgreSQL "baudorf-auth"; Verbindung aus /etc/baudorf/baudorf-auth.env bzw. Dev-Config)
var connectionString = config.GetConnectionString("DefaultConnection")
    ?? config["DB_CONNECTION"]
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' fehlt.");
builder.Services.AddDbContext<AuthDbContext>(o =>
{
    o.UseNpgsql(connectionString);
    o.UseOpenIddict();
});

// --- Identity (passwortlos: E-Mail-Code + optional/Pflicht Authenticator)
builder.Services
    .AddIdentity<BaudorfUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.SignIn.RequireConfirmedEmail = false; // Bestätigung erfolgt im Anmeldeschritt selbst
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<GermanIdentityErrorDescriber>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = ".BaudorfID";
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.LoginPath = "/Account/Login";
    o.LogoutPath = "/Account/Logout";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.ReturnUrlParameter = "returnUrl";
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
});
builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, o =>
{
    o.Cookie.Name = ".BaudorfID.2fa";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(10);
});

// Sitzungen serverseitig speichern → "Aktive Sitzungen" + gezieltes Abmelden.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<DbTicketStore>();
builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
    .Configure<DbTicketStore>((o, store) => o.SessionStore = store);

// Sicherheitsstempel häufig prüfen: Sperren/Rollenänderungen greifen schnell.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

// --- Data Protection (Cookies, Challenge-Cookie, Sitzungstickets)
var keysPath = config["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath)) keysPath = Path.Combine(builder.Environment.ContentRootPath, "keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("Baudorf.Auth");

// --- OpenIddict (OIDC-Server für baudorf.de, CRM, PropertyCare)
var certPassword = config["Certificates:Password"];
var signing = CertificateStore.LoadOrCreate(keysPath, "signing", X509KeyUsageFlags.DigitalSignature, certPassword);
var encryption = CertificateStore.LoadOrCreate(keysPath, "encryption", X509KeyUsageFlags.KeyEncipherment, certPassword);

builder.Services.AddOpenIddict()
    .AddCore(o => o.UseEntityFrameworkCore().UseDbContext<AuthDbContext>())
    .AddServer(o =>
    {
        o.SetAuthorizationEndpointUris("connect/authorize")
         .SetTokenEndpointUris("connect/token")
         .SetUserInfoEndpointUris("connect/userinfo")
         .SetEndSessionEndpointUris("connect/logout")
         .SetRevocationEndpointUris("connect/revoke");

        o.AllowAuthorizationCodeFlow().AllowRefreshTokenFlow().AllowClientCredentialsFlow()
         .RequireProofKeyForCodeExchange();
        o.RegisterPromptValues(PromptValues.Create);
        o.RegisterScopes(Scopes.OpenId, Scopes.Email, Scopes.Profile, Scopes.Roles, Scopes.OfflineAccess);
        o.RegisterScopes([.. Maschinenzugang.Empfaenger.Keys]);

        o.SetAccessTokenLifetime(TimeSpan.FromMinutes(30))
         .SetRefreshTokenLifetime(TimeSpan.FromDays(14));

        o.AddSigningCertificate(signing).AddEncryptionCertificate(encryption);
        // Signiert statt verschlüsselt: das CRM prüft die Tokens der Websites selbst (JWKS).
        o.DisableAccessTokenEncryption();

        o.UseAspNetCore()
         .EnableAuthorizationEndpointPassthrough()
         .EnableTokenEndpointPassthrough()
         .EnableUserInfoEndpointPassthrough()
         .EnableEndSessionEndpointPassthrough()
         .EnableStatusCodePagesIntegration();
    })
    .AddValidation(o =>
    {
        o.UseLocalServer();
        o.UseAspNetCore();
    });

// --- Anwendungsdienste
builder.Services.Configure<AuthSiteOptions>(config.GetSection(AuthSiteOptions.SectionName));
builder.Services.Configure<SecurityOptions>(config.GetSection(SecurityOptions.SectionName));
builder.Services.AddSingleton<IClientCatalog, ClientCatalog>();
builder.Services.AddScoped<AppRoleService>();
builder.Services.AddScoped<AdminUserService>();
builder.Services.AddScoped<EmailLoginService>();
builder.Services.AddScoped<SignInFlow>();
builder.Services.AddScoped<AuthenticatorSetup>();
builder.Services.AddSingleton<AuthMailTemplates>();
builder.Services.AddSingleton<LoginChallengeCookie>();

builder.Services.Configure<EmailOptions>(config.GetSection(EmailOptions.SectionName));
if (!string.IsNullOrWhiteSpace(config["Email:Host"]))
    builder.Services.AddScoped<IEmailService, SmtpEmailService>();
else
    builder.Services.AddScoped<IEmailService, LoggingEmailService>(); // Dev: Code steht im Log

builder.Services.Configure<TurnstileOptions>(config.GetSection(TurnstileOptions.SectionName));
builder.Services.AddHttpClient<ITurnstileVerifier, TurnstileVerifier>();

// --- Rate Limiting: Code-Anforderung und -Eingabe pro IP drosseln
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Nur POST zählt (Code anfordern/prüfen) — das Öffnen der Seiten bleibt unbegrenzt.
    o.AddPolicy("login", http => HttpMethods.IsPost(http.Request.Method)
        ? RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "anon",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 })
        : RateLimitPartition.GetNoLimiter("get"));
});

builder.Services.AddAuthorization(o =>
    o.AddPolicy("IdAdmin", p => p.RequireRole(AuthRoles.IdAdmin)));

builder.Services.AddControllers();
builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Account/Manage");
    o.Conventions.AuthorizeFolder("/Admin", "IdAdmin");
});

var app = builder.Build();

// Hinter Nginx: Schema (https) und echte Client-IP übernehmen.
var forwarded = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwarded.KnownIPNetworks.Clear();
forwarded.KnownProxies.Clear();
app.UseForwardedHeaders(forwarded);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();

// Sicherheits-Header. frame-src: Front-Channel-Logout lädt die Abmelde-URLs der Anwendungen.
var clientOrigins = app.Services.GetRequiredService<IClientCatalog>().All
    .SelectMany(c => c.RedirectUris.Concat(c.PostLogoutRedirectUris).Append(c.FrontChannelLogoutUri ?? ""))
    .Where(u => Uri.TryCreate(u, UriKind.Absolute, out _))
    .Select(u => new Uri(u).GetLeftPart(UriPartial.Authority))
    .Distinct().ToList();
// Apps kehren über ein eigenes Schema zurück (de.baudorf.crm:/…): Chrome prüft form-action auch für diese Weiterleitung.
var appSchemes = app.Services.GetRequiredService<IClientCatalog>().Mobile
    .SelectMany(c => c.RedirectUris).Select(u => new Uri(u).Scheme + ":").Distinct();
var csp = string.Join("; ",
    "default-src 'self'",
    "img-src 'self' data:",
    "style-src 'self' 'unsafe-inline'", // Turnstile setzt Inline-Styles
    "script-src 'self' https://challenges.cloudflare.com",
    "frame-src https://challenges.cloudflare.com " + string.Join(' ', clientOrigins),
    "connect-src 'self' https://challenges.cloudflare.com",
    "form-action 'self' " + string.Join(' ', clientOrigins.Concat(appSchemes)),
    "frame-ancestors 'none'",
    "base-uri 'self'",
    "object-src 'none'");
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["X-Frame-Options"] = "DENY";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    h["Content-Security-Policy"] = csp;
    await next();
});

app.UseStaticFiles();
app.Use(Sprache.Middleware); // DE/EN pro Anfrage
app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapRazorPages();

using (var scope = app.Services.CreateScope())
{
    await AuthSeeder.SeedAsync(scope.ServiceProvider);
}

app.Run();
