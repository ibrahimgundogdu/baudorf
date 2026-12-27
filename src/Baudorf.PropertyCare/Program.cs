using Baudorf.Shared.Eingang;
using Baudorf.Shared.Storage;
using System.Threading.RateLimiting;
using Baudorf.PropertyCare.Data;
using Baudorf.PropertyCare.Services;
using Baudorf.Shared.Email;
using Baudorf.Shared.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// --- Datenbank baudorf-propertycare (Code-First, Migrationen beim Start)
var connectionString = config.GetConnectionString("DefaultConnection")
    ?? config["DB_CONNECTION"]
    ?? throw new InvalidOperationException("Keine Verbindung zur Property-Care-Datenbank konfiguriert (DB_CONNECTION).");
builder.Services.AddDbContext<PcDbContext>(o => o.UseNpgsql(connectionString));

builder.Services.Configure<SiteOptions>(config.GetSection(SiteOptions.SectionName));
builder.Services.Configure<EmailOptions>(config.GetSection(EmailOptions.SectionName));
builder.Services.Configure<TurnstileOptions>(config.GetSection(TurnstileOptions.SectionName));
builder.Services.AddHttpClient<ITurnstileVerifier, TurnstileVerifier>();
if (string.IsNullOrWhiteSpace(config["Email:Host"]))
    builder.Services.AddSingleton<IEmailService, LoggingEmailService>();
else
    builder.Services.AddSingleton<IEmailService, SmtpEmailService>();
// Berichtsfotos und Dokumente: Cloudflare R2 (privater Bucket), lokal ein Ordner außerhalb von wwwroot
var lokalerSpeicher = config["Site:StoragePath"];
if (string.IsNullOrWhiteSpace(lokalerSpeicher)) lokalerSpeicher = Path.Combine(builder.Environment.ContentRootPath, "storage");
builder.Services.AddDateiSpeicher(config, lokalerSpeicher, r2Pflicht: !builder.Environment.IsDevelopment());
// Formulare zusätzlich ins CRM (crm.baudorf.de/eingang), im Hintergrund mit Wiederholung
builder.Services.AddEingangSender<PcDbContext>(config);
builder.Services.AddScoped<Kundenzugang>();
builder.Services.AddSingleton(sp =>
{
    var s = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SiteOptions>>().Value;
    return new EinladungsKontakt(s.BaseUrl, s.Telefon);
});
builder.Services.AddScoped<Einladungsdienst>();
builder.Services.AddScoped<Zugaenge>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<HeroBanner>();
builder.Services.AddSingleton<Inhaltsdienst>();
builder.Services.AddSingleton<SiteAktuell>();
builder.Services.AddHttpContextAccessor();

// --- Kundenbereich: Anmeldung ausschließlich über Baudorf ID (auth.baudorf.de)
var id = config.GetSection("BaudorfId");
var authority = id["Authority"] ?? "https://auth.baudorf.de";
builder.Services.AddAuthentication(o =>
    {
        o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        // Erst die eigene Anmeldeseite zeigen, von dort weiter zu Baudorf ID
        o.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(o =>
    {
        o.Cookie.Name = "__Host-baudorf-pc";
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.AccessDeniedPath = "/konto/kein-zugang";
        o.LoginPath = "/konto/anmelden";
        o.ReturnUrlParameter = "r";
    })
    .AddOpenIdConnect(o =>
    {
        o.Authority = authority;
        o.ClientId = id["ClientId"] ?? "propertycare";
        o.ClientSecret = id["ClientSecret"]; // NUR Production.json / Env / Development.json
        o.ResponseType = "code";
        o.ResponseMode = "query"; // form_post-Auto-Submit blockiert die CSP von Baudorf ID
        o.UsePkce = true;
        o.Scope.Clear();
        foreach (var s in new[] { "openid", "profile", "email", "roles" }) o.Scope.Add(s);
        o.MapInboundClaims = false;
        o.GetClaimsFromUserInfoEndpoint = false;
        o.SaveTokens = false;
        o.TokenValidationParameters.NameClaimType = "name";
        o.TokenValidationParameters.RoleClaimType = "role";
        o.CallbackPath = "/signin-oidc";
        o.SignedOutCallbackPath = "/signout-callback-oidc";
        o.RemoteSignOutPath = "/signout-oidc";
        o.Events.OnRedirectToIdentityProvider = ctx =>
        {
            // Anmeldeseite von Baudorf ID in der Sprache des Kunden
            ctx.ProtocolMessage.UiLocales = Sprache.Code;
            // Einladung: Baudorf ID mit der eingeladenen E-Mail-Adresse vorbelegen
            if (ctx.Properties.Items.TryGetValue("login_hint", out var hint) && !string.IsNullOrEmpty(hint))
                ctx.ProtocolMessage.LoginHint = hint;
            if (ctx.Properties.Items.TryGetValue("prompt", out var prompt) && prompt == "create")
                ctx.ProtocolMessage.Prompt = "create";
            return Task.CompletedTask;
        };
        o.Events.OnTokenValidated = async ctx =>
        {
            var idToken = ctx.TokenEndpointResponse?.IdToken ?? ctx.ProtocolMessage?.IdToken;
            if (!string.IsNullOrEmpty(idToken))
                ctx.Properties!.StoreTokens([new AuthenticationToken { Name = "id_token", Value = idToken }]);
            // Freigaben (per E-Mail angelegt) mit dem Baudorf-ID-Konto verknüpfen.
            await ctx.HttpContext.RequestServices.GetRequiredService<Kundenzugang>().VerknuepfenAsync(ctx.Principal!);
        };
        o.Events.OnRemoteFailure = ctx =>
        {
            ctx.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>()
                .LogWarning(ctx.Failure, "Anmeldung über Baudorf ID fehlgeschlagen.");
            ctx.Response.Redirect("/konto/fehler");
            ctx.HandleResponse();
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization(o =>
{
    // Kunden brauchen keine Rolle in Baudorf ID: was jemand sieht, entscheidet allein die
    // Objektfreigabe (ObjektZugang, entsteht über eine Einladung). Rollen gibt es nur fürs Team.
    o.AddPolicy(Rollen.PolicyKunde, p => p.RequireAuthenticatedUser());
    o.AddPolicy(Rollen.PolicyVerwaltung, p => p.RequireRole(Rollen.Admin, Rollen.Verwalter).RequireClaim("amr", "mfa"));
});

builder.Services.AddControllersWithViews()
    .AddViewOptions(o => o.HtmlHelperOptions.ClientValidationEnabled = false);
builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "__Host-baudorf-pc-af";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("anfrage", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
    o.AddPolicy("kunde", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst("sub")?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
});

// --- Data Protection (Cookie-Schlüssel überleben Neustarts)
var keysPath = config["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath)) keysPath = Path.Combine(builder.Environment.ContentRootPath, "keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("Baudorf.PropertyCare");

var app = builder.Build();

// Einmalig/bei neuen Bildern: dotnet Baudorf.PropertyCare.dll --medien-hochladen
// lädt wwwroot/img in den öffentlichen R2-Bucket (Abschnitt R2Medien).
if (args.Contains("--medien-hochladen"))
{
    var mo = config.GetSection("R2Medien").Get<R2Options>() ?? new R2Options();
    if (!mo.Konfiguriert) { Console.Error.WriteLine("R2Medien ist nicht konfiguriert."); return; }
    using var r2 = new R2Speicher(mo);
    var typen = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
    foreach (var datei in Directory.EnumerateFiles(Path.Combine(app.Environment.WebRootPath, "img")))
    {
        if (!typen.TryGetContentType(datei, out var typ)) typ = "application/octet-stream";
        await using var f = File.OpenRead(datei);
        await r2.SpeichernAsync(f, Path.GetFileName(datei), typ);
        Console.WriteLine("hochgeladen: " + Path.GetFileName(datei));
    }
    return;
}

// Formulare nur von echten Menschen: außerhalb der Entwicklung ist Turnstile Pflicht.
if (!app.Environment.IsDevelopment() && !app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<TurnstileOptions>>().Value.Enabled)
    throw new InvalidOperationException("Turnstile ist nicht konfiguriert (Turnstile__SiteKey / Turnstile__SecretKey). Ohne Spamschutz startet die Website nicht.");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PcDbContext>();
    await db.Database.MigrateAsync();
    await Startinhalte.AnlegenAsync(db);
    if (app.Environment.IsDevelopment())
        await DemoDaten.AnlegenAsync(db, scope.ServiceProvider.GetRequiredService<IDateiSpeicher>(), app.Environment, config["Demo:Email"]);
}

var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
forwarded.KnownIPNetworks.Clear();
forwarded.KnownProxies.Clear();
app.UseForwardedHeaders(forwarded);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/fehler");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseSprache();

// Sicherheits-Header. Turnstile (Cloudflare) nur fürs Anfrageformular; kein Tracking.
var authOrigin = new Uri(authority).GetLeftPart(UriPartial.Authority);
var medienUrl = config["Site:MedienUrl"]?.TrimEnd('/');
if (!string.IsNullOrWhiteSpace(medienUrl)) Bilder.Basis = medienUrl;
var medienOrigin = Uri.TryCreate(medienUrl, UriKind.Absolute, out var mu) ? " " + mu.GetLeftPart(UriPartial.Authority) : "";
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    var logout = ctx.Request.Path.StartsWithSegments("/signout-oidc");
    var privat = Sprache.IstFesterPfad(ctx.Request.Path);
    h["X-Content-Type-Options"] = "nosniff";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    if (privat) h["X-Robots-Tag"] = "noindex, nofollow";
    if (privat && !logout) h["Cache-Control"] = "no-store";
    if (!logout) h["X-Frame-Options"] = "DENY";
    h["Content-Security-Policy"] = string.Join("; ",
        "default-src 'self'",
        "img-src 'self' data:" + medienOrigin,
        "media-src 'self'" + medienOrigin,
        "style-src 'self'",
        "style-src-attr 'unsafe-inline'",
        "script-src 'self' https://challenges.cloudflare.com",
        "frame-src https://challenges.cloudflare.com",
        "connect-src 'self' https://challenges.cloudflare.com",
        "form-action 'self' " + authOrigin,
        "frame-ancestors " + (logout ? authOrigin : "'none'"),
        "base-uri 'self'",
        "object-src 'none'");
    await next();
});

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        if (c.Context.Request.Path.StartsWithSegments("/img") || c.Context.Request.Path.StartsWithSegments("/media"))
            c.Context.Response.Headers.CacheControl = "public, max-age=2592000";
    }
});
// Im CRM gepflegte Inhalte bereitstellen (höchstens alle 30 Sekunden neu geladen)
app.Use(async (ctx, next) =>
{
    await ctx.RequestServices.GetRequiredService<Inhaltsdienst>().AktuellAsync();
    await next();
});
app.UseStatusCodePagesWithReExecute("/fehler", "?code={0}");
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapGet("/healthz", () => Results.Text("ok"));

app.Run();
