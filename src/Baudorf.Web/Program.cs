using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Baudorf.Web.Data;
using Baudorf.Web.Models;
using Baudorf.Web.Models.Entities;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// --- Datenbank (PostgreSQL, Code-First) ---
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// --- Identity (ApplicationUser + Rollen) ---
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        // Anmeldung ausschließlich über Baudorf ID (E-Mail-Code + ggf. Authenticator);
        // lokal gibt es keine Passwörter mehr.
        options.SignIn.RequireConfirmedAccount = false;
        options.User.RequireUniqueEmail = true;

        // Brute-Force-Schutz: Konto nach 5 Fehlversuchen 15 Min. sperren.
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<GermanIdentityErrorDescriber>()
    .AddClaimsPrincipalFactory<AdditionalUserClaimsPrincipalFactory>();

// --- Baudorf ID (OIDC, auth.baudorf.de) ---
var baudorfIdSection = builder.Configuration.GetSection(BaudorfIdOptions.SectionName);
builder.Services.Configure<BaudorfIdOptions>(baudorfIdSection);
var baudorfId = baudorfIdSection.Get<BaudorfIdOptions>() ?? new BaudorfIdOptions();
builder.Services.AddScoped<BaudorfIdSignIn>();
builder.Services.AddAuthentication()
    .AddOpenIdConnect(BaudorfIdOptions.Scheme, "Baudorf ID", o =>
    {
        o.Authority = baudorfId.Authority;
        o.ClientId = baudorfId.ClientId;
        o.ClientSecret = baudorfId.ClientSecret;
        o.ResponseType = "code";
        // Code per Redirect statt form_post: das Auto-Submit-Skript von form_post blockiert die CSP von Baudorf ID.
        o.ResponseMode = "query";
        o.UsePkce = true;
        o.Scope.Clear();
        foreach (var scope in new[] { "openid", "profile", "email", "roles" }) o.Scope.Add(scope);
        o.MapInboundClaims = false;
        o.GetClaimsFromUserInfoEndpoint = false;
        o.TokenValidationParameters.NameClaimType = "name";
        o.TokenValidationParameters.RoleClaimType = "role";

        // Nach der Anmeldung direkt das lokale Identity-Cookie setzen (siehe BaudorfIdSignIn).
        o.SignInScheme = IdentityConstants.ApplicationScheme;
        o.SignOutScheme = IdentityConstants.ApplicationScheme;
        o.CallbackPath = "/signin-oidc";
        o.SignedOutCallbackPath = "/signout-callback-oidc";
        o.RemoteSignOutPath = "/signout-oidc"; // Front-Channel-Logout von Baudorf ID

        o.Events.OnTokenValidated = ctx =>
            ctx.HttpContext.RequestServices.GetRequiredService<BaudorfIdSignIn>().OnTokenValidatedAsync(ctx);
        o.Events.OnRemoteFailure = ctx =>
        {
            ctx.HttpContext.RequestServices.GetRequiredService<ILogger<BaudorfIdOptions>>()
                .LogWarning(ctx.Failure, "Anmeldung über Baudorf ID fehlgeschlagen.");
            ctx.Response.Redirect("/Identity/Account/Login?fehler=true");
            ctx.HandleResponse();
            return Task.CompletedTask;
        };
    });

// Login-Protokoll: bei jeder Anmeldung einen LoginEvent speichern.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    // Sitzung 14 Tage gültig, gleitend verlängert — kein Rauswurf nach kurzer Inaktivität.
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
    options.Events.OnSignedIn = async ctx =>
    {
        var sp = ctx.HttpContext.RequestServices;
        var dbx = sp.GetRequiredService<ApplicationDbContext>();
        var userId = ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        dbx.LoginEvents.Add(new LoginEvent
        {
            UserId = userId,
            Email = ctx.Principal?.Identity?.Name,
            IpAdresse = ctx.HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent = ctx.HttpContext.Request.Headers.UserAgent.ToString()
        });
        await dbx.SaveChangesAsync();
    };
});

// SecurityStamp seltener prüfen (Standard 30 Min.) — verhindert schnelle Abmeldungen,
// wenn sich am Konto etwas ändert. 12 Stunden ist für ein kleines Admin-Team ausreichend.
builder.Services.Configure<SecurityStampValidatorOptions>(o =>
{
    o.ValidationInterval = TimeSpan.FromHours(12);
    // Beim Erneuern des Cookies den Hinweis auf den zweiten Faktor (amr) aus Baudorf ID behalten.
    o.OnRefreshingPrincipal = ctx =>
    {
        if (ctx.NewPrincipal?.Identity is System.Security.Claims.ClaimsIdentity neu && ctx.CurrentPrincipal is not null)
            foreach (var amr in ctx.CurrentPrincipal.FindAll("amr")) neu.AddClaim(new System.Security.Claims.Claim("amr", amr.Value));
        return Task.CompletedTask;
    };
});

// --- Site-/SEO-Konfiguration ---
builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection(SiteOptions.SectionName));

// --- Turnstile (CAPTCHA, optional) ---
builder.Services.Configure<TurnstileOptions>(builder.Configuration.GetSection(TurnstileOptions.SectionName));
builder.Services.AddHttpClient<ITurnstileVerifier, TurnstileVerifier>();

// --- Anwendungsdienste ---
// Medien: Produktion eigener Cloudflare-R2-Bucket von baudorf.de (Pflicht), Entwicklung wwwroot/uploads.
var r2 = builder.Configuration.GetSection("R2").Get<Baudorf.Shared.Storage.R2Options>() ?? new();
var medienUrl = builder.Configuration["Site:MedienUrl"]?.TrimEnd('/') ?? "";
if (r2.Konfiguriert)
{
    if (string.IsNullOrWhiteSpace(medienUrl))
        throw new InvalidOperationException("Site:MedienUrl fehlt (öffentliche Domain des R2-Buckets, z. B. https://medien.baudorf.de).");
    builder.Services.AddSingleton<IStorageService>(sp =>
        new R2StorageService(r2, medienUrl, sp.GetRequiredService<ILogger<R2StorageService>>()));
}
else if (!builder.Environment.IsDevelopment())
    throw new InvalidOperationException("R2 ist nicht konfiguriert (R2__AccountId, R2__AccessKeyId, R2__SecretAccessKey, R2__Bucket, Site__MedienUrl).");
else
    builder.Services.AddScoped<IStorageService>(sp =>
        new LocalStorageService(builder.Environment.WebRootPath, sp.GetRequiredService<ILogger<LocalStorageService>>()));
builder.Services.AddScoped<ISiteSettings, SiteSettingsService>();
builder.Services.AddScoped<IMediaLibrary, MediaLibrary>();

// SEO-Weiterleitungen (alte, indexierte URLs → neue Adressen) + 404-Protokoll.
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IRedirectService, RedirectService>();
builder.Services.AddSingleton<ILookupService, LookupService>();
builder.Services.AddSingleton<ISocialLinkService, SocialLinkService>();

// E-Mail: echter SMTP-Versand, sobald "Email:Host" konfiguriert ist (appsettings.Production.json /
// Umgebungsvariablen). Ohne Host → Log-Only (kein realer Versand). Steuert auch die 2FA-Methode:
// bei konfiguriertem SMTP läuft die Zwei-Faktor-Anmeldung über einen per E-Mail zugestellten Code.
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
var emailConfigured = !string.IsNullOrWhiteSpace(builder.Configuration["Email:Host"]);
if (emailConfigured)
    builder.Services.AddScoped<IEmailService, SmtpEmailService>();
else
    builder.Services.AddScoped<IEmailService, LoggingEmailService>();

// Formulare zusätzlich ins CRM (crm.baudorf.de/eingang), im Hintergrund mit Wiederholung.
Baudorf.Shared.Eingang.EingangSenderExtensions.AddEingangSender<ApplicationDbContext>(builder.Services, builder.Configuration);

// --- Autorisierung ---
builder.Services.AddAuthorization(options =>
{
    // Adminbereich: Rolle aus Baudorf ID UND Anmeldung mit zweitem Faktor (amr=mfa).
    options.AddPolicy("AdminArea", p => p.RequireRole(Roles.Admin, Roles.Redakteur).RequireClaim("amr", "mfa"));
});

// --- Rate Limiting (Kontaktformular gegen Spam) ---
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("kontakt", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0
            }));

    // Login: Brute-Force zusätzlich pro IP drosseln.
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 8,
                Window = TimeSpan.FromMinutes(5),
                QueueLimit = 0
            }));
});

// Mehrsprachigkeit (Admin-Panel DE/EN): deutsche Texte sind die Schlüssel, nur die
// englische Übersetzung wird in Resources/SharedResource.en.resx gepflegt.
// Kein ResourcesPath: die .resx liegt neben der Klasse SharedResource (gleicher Namespace),
// daher heißt die Ressource "Baudorf.Web.SharedResource(.en)" — genau das sucht der Localizer.
builder.Services.AddLocalization();

// Non-nullable Reference-Types (z. B. "string Slug") NICHT automatisch als Pflichtfeld
// behandeln — sonst erzeugt jedes solche Formularfeld ein client-seitiges "required",
// obwohl der Wert serverseitig erzeugt wird (Slugs). Pflichtfelder nutzen explizit [Required].
builder.Services.AddControllersWithViews(options =>
{
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    // Zahlenfelder kulturunabhängig binden (type="number" sendet immer "18.5").
    options.ModelBinderProviders.Insert(0, new InvariantNumberModelBinderProvider());
})
    .AddViewLocalization();
builder.Services.AddRazorPages();

// Unterstützte Kulturen: Standard Deutsch, optional Englisch (per Cookie umschaltbar).
var supportedCultures = new[] { "de", "en" };
builder.Services.Configure<Microsoft.AspNetCore.Builder.RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture("de")
        .AddSupportedCultures(supportedCultures)
        .AddSupportedUICultures(supportedCultures);
    // Nur Cookie berücksichtigen — die Browsersprache soll die Seite NICHT automatisch umstellen
    // (öffentliche Site bleibt Deutsch; Umschalten erfolgt bewusst im Admin).
    options.RequestCultureProviders =
    [
        new Microsoft.AspNetCore.Localization.CookieRequestCultureProvider()
    ];
});

// Antiforgery-Token auch per Header (für den JS-Consent-POST).
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");

// Data-Protection-Schlüssel dauerhaft ablegen — sonst werden Auth-Cookies bei jedem
// App-Neustart/AppPool-Recycle ungültig (Nutzer wird ausgeloggt). Standardmäßig AUSSERHALB
// des Site-Ordners (Windows: C:\ProgramData\Baudorf\keys), damit ein Deploy die Schlüssel
// nicht überschreibt. Per Konfiguration überschreibbar: "DataProtection:KeysPath".
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath))
{
    keysPath = OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Baudorf", "keys")
        : Path.Combine(builder.Environment.ContentRootPath, "keys");
}
try { Directory.CreateDirectory(keysPath); }
catch { keysPath = Path.Combine(builder.Environment.ContentRootPath, "keys"); Directory.CreateDirectory(keysPath); }

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("Baudorf");

var app = builder.Build();

// Hinter dem Nginx-Reverse-Proxy (Linux/Hetzner) das Original-Schema (https) und die
// echte Client-IP übernehmen — sonst würde UseHttpsRedirection() in eine Schleife laufen
// und Rate-Limit/Logs zeigten nur die Proxy-IP. Auf IIS/Windows unschädlich.
var forwardedOptions = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                     | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
};
forwardedOptions.KnownIPNetworks.Clear();
forwardedOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOptions);

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

// Zur Laufzeit hochgeladene Dateien (wwwroot/uploads) von der Festplatte ausliefern.
// MapStaticAssets() bedient nur die zur Build-Zeit bekannten Assets — Uploads sind
// dort nicht enthalten und würden sonst 404 liefern.
app.UseStaticFiles();

// Sprache (DE/EN) aus dem Cookie anwenden (Admin-Umschalter).
app.UseRequestLocalization();

// Eigene Fehlerseiten (404 etc.) + Protokollierung kaputter URLs. NACH StaticFiles, damit
// fehlende Assets nicht neu ausgeführt werden; das Ziel /Fehler/{code} rendert die Markenseite.
app.UseStatusCodePagesWithReExecute("/Fehler/{0}");

// Alte, in Google indexierte URLs per 301 auf die neuen Adressen umleiten (vor dem Routing).
app.UseMiddleware<Baudorf.Web.Services.SeoRedirectMiddleware>();

app.UseRouting();

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

// --- Migration + Seed ---
using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

// Einmaliger Umzug der alten Uploads nach R2: dotnet Baudorf.Web.dll --uploads-nach-r2 [--dry-run]
if (args.Contains("--uploads-nach-r2"))
{
    Environment.ExitCode = await UploadsNachR2.RunAsync(app.Services, app.Environment, args.Contains("--dry-run"));
    return;
}

app.Run();
