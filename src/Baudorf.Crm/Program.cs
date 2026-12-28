using Baudorf.Crm.Services.Push;
using Baudorf.Crm.Data;
using Baudorf.Crm.Services;
using Baudorf.Crm.Services.App;
using Baudorf.Crm.Services.Care;
using Baudorf.Crm.Services.Protokollierung;
using Baudorf.Crm.Services.Web;
using Baudorf.PropertyCare.Data;
using Baudorf.Shared.Eingang;
using Baudorf.Shared.Email;
using Baudorf.Shared.Storage;
using Baudorf.Web.Data;
using Baudorf.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// --- Datenbank baudorf-crm (Schema aus tools/crm-migration, keine EF-Migrationen)
var connectionString = config.GetConnectionString("DefaultConnection")
    ?? config["DB_CONNECTION"]
    ?? throw new InvalidOperationException("Keine Verbindung zur CRM-Datenbank konfiguriert (DB_CONNECTION).");
// Protokoll: jede Änderung in allen drei Datenbanken landet in crm.Protokoll (wer, wann, woher, vorher, nachher).
var protokollQuelle = NpgsqlDataSource.Create(connectionString);
builder.Services.AddSingleton(sp => new Protokollant(sp.GetRequiredService<IHttpContextAccessor>(), protokollQuelle, sp.GetRequiredService<ILogger<Protokollant>>()));
builder.Services.AddSingleton<ProtokollInterceptor>();
builder.Services.AddDbContext<CrmDbContext>((sp, o) => o.UseNpgsql(connectionString).AddInterceptors(sp.GetRequiredService<ProtokollInterceptor>()));

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<OrtsIndex>();
builder.Services.AddScoped<MatchingService>();
builder.Services.AddScoped<SuchprofilService>();
builder.Services.AddScoped<VerlaufService>();
builder.Services.AddScoped<FeedService>();
builder.Services.AddScoped<EingangService>();
builder.Services.AddScoped<WiderrufBestaetigung>();
builder.Services.AddHostedService<WiderrufBestaetiger>();
builder.Services.AddScoped<KalenderService>();
builder.Services.AddScoped<ChronikService>();
builder.Services.AddScoped<TerminService>();
builder.Services.AddScoped<TerminErinnerung>();
builder.Services.AddHostedService<TerminErinnerer>();

// --- Push-Nachrichten an die Android-App. Ohne Push__… läuft alles andere normal weiter.
builder.Services.Configure<PushOptionen>(config.GetSection("Push"));
builder.Services.AddSingleton<Fcm>();
builder.Services.AddSingleton<PushWecker>();
builder.Services.AddScoped<PushDienst>();
builder.Services.AddHostedService<PushVersand>();

// --- Telefone und Versionen der App. Die APK-Dateien liegen im privaten Bucket (AppR2, sonst der von Property Care)
//     im Ordner "app-android" und werden nur über das CRM ausgeliefert.
var appR2 = config.GetSection("AppR2").Get<R2Options>() is { Konfiguriert: true } eigener ? eigener : config.GetSection("CareR2").Get<R2Options>() ?? new();
if (appR2.Konfiguriert) { appR2.Praefix = "app-android"; builder.Services.AddSingleton(new AppAblage(new R2Speicher(appR2))); }
else if (builder.Environment.IsDevelopment()) builder.Services.AddSingleton(new AppAblage(new LokalerSpeicher(Path.Combine(builder.Environment.ContentRootPath, "storage", "app-android"))));
else throw new InvalidOperationException("Speicher für die App fehlt (AppR2__… oder CareR2__…).");
builder.Services.AddSingleton<AppBremse>();
builder.Services.AddScoped<TelefonDienst>();

// --- E-Mail und eigene Adresse für Links (Erinnerungen, Bestätigungen, Property Care)
builder.Services.Configure<CareOptions>(config.GetSection(CareOptions.SectionName));
builder.Services.Configure<EmailOptions>(config.GetSection(EmailOptions.SectionName));
if (string.IsNullOrWhiteSpace(config["Email:Host"]) && builder.Environment.IsDevelopment())
    builder.Services.AddSingleton<IEmailService, LoggingEmailService>();
else
    builder.Services.AddSingleton<IEmailService, SmtpEmailService>();

// --- Arbeitsbereich Property Care: eigene Datenbank (Migrationen wendet nur die Website an),
//     derselbe private R2-Bucket wie die Website. Ohne CARE_DB_CONNECTION bleibt er ausgeblendet.
var careConnection = config.GetConnectionString("Care") ?? config["CARE_DB_CONNECTION"];
var careAktiv = !string.IsNullOrWhiteSpace(careConnection);
builder.Services.AddSingleton(new CareStatus(careAktiv));
if (careAktiv)
{
    builder.Services.AddDbContext<PcDbContext>((sp, o) => o.UseNpgsql(careConnection).AddInterceptors(sp.GetRequiredService<ProtokollInterceptor>()));
    var careOrdner = config["Care:StoragePath"];
    if (string.IsNullOrWhiteSpace(careOrdner)) careOrdner = Path.Combine(builder.Environment.ContentRootPath, "..", "Baudorf.PropertyCare", "storage");
    builder.Services.AddDateiSpeicher(config, careOrdner, r2Pflicht: !builder.Environment.IsDevelopment(), abschnitt: "CareR2");
    builder.Services.AddScoped<BerichtService>();
    builder.Services.AddScoped<CareDokumente>();
    builder.Services.AddScoped<CareFotos>();
    var careAngaben = config.GetSection(CareOptions.SectionName).Get<CareOptions>() ?? new();
    builder.Services.AddSingleton(new EinladungsKontakt(careAngaben.BaseUrl, careAngaben.Telefon));
    builder.Services.AddScoped<Einladungsdienst>();
    builder.Services.AddHostedService<CareErinnerung>();
}

// --- Arbeitsbereich baudorf.de: Datenbank der Website (Migrationen wendet nur die Website an) und
//     ihr öffentlicher Medien-Bucket. Ohne WEB_DB_CONNECTION bleibt er ausgeblendet.
var webConnection = config.GetConnectionString("Web") ?? config["WEB_DB_CONNECTION"];
var webStatus = new WebStatus(!string.IsNullOrWhiteSpace(webConnection), (config["Web:BaseUrl"] ?? "https://baudorf.de").TrimEnd('/'), config["Web:MedienUrl"]);
builder.Services.AddSingleton(webStatus);
builder.Services.AddScoped<ObjektFotos>();
if (webStatus.Aktiv)
{
    builder.Services.AddDbContext<ApplicationDbContext>((sp, o) => o.UseNpgsql(webConnection).AddInterceptors(sp.GetRequiredService<ProtokollInterceptor>()));
    builder.Services.AddScoped<WebAblage>();
    builder.Services.AddScoped<WebMedien>();
    var webR2 = config.GetSection("WebR2").Get<R2Options>() ?? new();
    if (webR2.Konfiguriert && !string.IsNullOrWhiteSpace(webStatus.MedienUrl))
        builder.Services.AddSingleton<IStorageService>(sp => new R2StorageService(webR2, webStatus.MedienUrl, sp.GetRequiredService<ILogger<R2StorageService>>()));
    else if (builder.Environment.IsDevelopment())
        builder.Services.AddSingleton<IStorageService>(sp => new LocalStorageService(
            Path.Combine(builder.Environment.ContentRootPath, "..", "Baudorf.Web", "wwwroot"), sp.GetRequiredService<ILogger<LocalStorageService>>()));
    else
        throw new InvalidOperationException("Medienspeicher von baudorf.de fehlt (WebR2__AccountId, WebR2__AccessKeyId, WebR2__SecretAccessKey, WebR2__Bucket, Web__MedienUrl).");
}

// --- Anmeldung ausschließlich über Baudorf ID (auth.baudorf.de)
var id = config.GetSection("BaudorfId");
var authority = id["Authority"] ?? "https://auth.baudorf.de";
builder.Services.AddAuthentication(o =>
    {
        o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        o.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(o =>
    {
        o.Cookie.Name = "__Host-baudorf-crm";
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.ExpireTimeSpan = TimeSpan.FromHours(12);
        o.SlidingExpiration = true;
        o.AccessDeniedPath = "/konto/kein-zugang";
    })
    .AddOpenIdConnect(o =>
    {
        o.Authority = authority;
        o.ClientId = id["ClientId"] ?? "crm";
        o.ClientSecret = id["ClientSecret"]; // NUR appsettings.Production.json / Development.json
        o.ResponseType = "code";
        // Code per Redirect: das form_post-Auto-Submit blockiert die CSP von Baudorf ID.
        o.ResponseMode = "query";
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
        o.RemoteSignOutPath = "/signout-oidc"; // Front-Channel-Logout von Baudorf ID
        o.Events.OnRedirectToIdentityProvider = ctx =>
        {
            // Hintergrund-Speichern (care.js) bei abgelaufener Sitzung: 401 statt Umleitung zur Anmeldung
            if (ctx.Request.Headers.XRequestedWith == "fetch")
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                ctx.HandleResponse();
            }
            ctx.ProtocolMessage.UiLocales = Sprache.Code; // Anmeldeseite in derselben Sprache
            return Task.CompletedTask;
        };
        o.Events.OnTokenValidated = async ctx =>
        {
            // id_token für die Abmeldung (id_token_hint) im Cookie behalten — sonst nichts.
            var idToken = ctx.TokenEndpointResponse?.IdToken ?? ctx.ProtocolMessage?.IdToken;
            if (!string.IsNullOrEmpty(idToken))
                ctx.Properties!.StoreTokens([new AuthenticationToken { Name = "id_token", Value = idToken }]);
            // Adresse für Erinnerungen merken. Ein Fehler hier darf die Anmeldung nie verhindern.
            try { if (ctx.Principal is { } wer) await ctx.HttpContext.RequestServices.GetRequiredService<KalenderService>().MerkenAsync(wer); }
            catch (Exception ex) { ctx.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>().LogWarning(ex, "Benutzer für Erinnerungen nicht gespeichert."); }
        };
        o.Events.OnRemoteFailure = ctx =>
        {
            ctx.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>()
                .LogWarning(ctx.Failure, "Anmeldung über Baudorf ID fehlgeschlagen.");
            ctx.Response.Redirect("/konto/fehler");
            ctx.HandleResponse();
            return Task.CompletedTask;
        };
    })
    // Nur für /api/eingang: Zugriffstoken einer Website (client_credentials), nie eine Benutzersitzung.
    .AddJwtBearer(EingangApi.Schema, o =>
    {
        o.Authority = authority;
        o.Audience = "crm-eingang";
        o.MapInboundClaims = false;
        o.TokenValidationParameters.ValidTypes = ["at+jwt"];
        o.TokenValidationParameters.ClockSkew = TimeSpan.FromMinutes(1);
    })
    // Nur für /api/app: Zugriffstoken der Android-App für eine angemeldete Person.
    .AddJwtBearer(AppApi.Schema, o =>
    {
        o.Authority = authority;
        o.Audience = AppApi.Empfaenger;
        o.MapInboundClaims = false;
        o.TokenValidationParameters.ValidTypes = ["at+jwt"];
        o.TokenValidationParameters.ClockSkew = TimeSpan.FromMinutes(1);
        o.TokenValidationParameters.NameClaimType = "name";
        o.TokenValidationParameters.RoleClaimType = "role";
    });

builder.Services.AddAuthorization(o =>
{
    o.AddPolicy(EingangApi.Schema, p => p.AddAuthenticationSchemes(EingangApi.Schema).RequireAuthenticatedUser()
        .RequireAssertion(c => c.User.FindAll("scope").SelectMany(s => s.Value.Split(' ')).Contains(EingangOptions.Scope)));
    o.AddPolicy(AppApi.Schema, p => p.AddAuthenticationSchemes(AppApi.Schema).RequireAuthenticatedUser().RequireRole(CrmRollen.Alle));
    // Jede Seite verlangt eine CRM-Rolle aus Baudorf ID (Baudorf ID lässt ohne Rolle gar nicht erst durch).
    o.AddPolicy(CrmRollen.PolicyZugang, p => p.RequireAuthenticatedUser().RequireRole(CrmRollen.Alle));
    o.AddPolicy(CrmRollen.PolicyBearbeiten, p => p.RequireRole(CrmRollen.Admin, CrmRollen.Vertrieb));
    // Admin zusätzlich nur mit zweitem Faktor (Baudorf ID erzwingt 2FA für Admins).
    o.AddPolicy(CrmRollen.PolicyAdmin, p => p.RequireRole(CrmRollen.Admin).RequireClaim("amr", "mfa"));
    o.AddPolicy(CrmRollen.PolicyCare, p => p.RequireAuthenticatedUser().RequireAssertion(c => careAktiv && c.User.DarfCare()));
    o.AddPolicy(CrmRollen.PolicyWeb, p => p.RequireAuthenticatedUser().RequireAssertion(c => webStatus.Aktiv && c.User.DarfWeb()));
    o.FallbackPolicy = o.GetPolicy(CrmRollen.PolicyZugang);
});

builder.Services.AddControllersWithViews(o => o.Filters.Add(new AuthorizeFilter(CrmRollen.PolicyZugang)))
    .AddViewOptions(o => o.HtmlHelperOptions.ClientValidationEnabled = false)
    .AddDataAnnotationsLocalization(o => o.DataAnnotationLocalizerProvider = (_, _) => new SpracheLocalizer());
builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "__Host-baudorf-crm-af";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.HeaderName = "X-CSRF-TOKEN";
});

// --- Data Protection (Cookie-Schlüssel überleben Neustarts)
var keysPath = config["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath)) keysPath = Path.Combine(builder.Environment.ContentRootPath, "keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("Baudorf.Crm");

var app = builder.Build();

// Neue Version der App veröffentlichen: Baudorf.Crm.dll app-version <datei.apk> <angaben.json>, danach endet das Programm.
if (args is ["app-version", ..])
{
    Environment.ExitCode = await AppVeroeffentlichen.AusfuehrenAsync(app.Services, args[1..]);
    return;
}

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
    app.UseExceptionHandler("/fehler");
    app.UseHsts();
}
app.UseHttpsRedirection();

app.Use(Sprache.Middleware);

// Sicherheits-Header. Nur der Front-Channel-Logout darf von Baudorf ID eingebettet werden.
var authOrigin = new Uri(authority).GetLeftPart(UriPartial.Authority);
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    var logout = ctx.Request.Path.StartsWithSegments("/signout-oidc");
    h["X-Content-Type-Options"] = "nosniff";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    h["X-Robots-Tag"] = "noindex, nofollow";
    if (!logout) h["X-Frame-Options"] = "DENY";
    h["Content-Security-Policy"] = string.Join("; ",
        "default-src 'self'",
        "img-src " + string.Join(' ', ["'self'", "data:", "blob:", .. webStatus.BildQuellen]),
        "media-src " + string.Join(' ', ["'self'", .. webStatus.BildQuellen]),
        "style-src 'self'",
        "style-src-attr 'unsafe-inline'", // nur style="" (Balkenbreiten), keine <style>-Blöcke
        "script-src 'self'",
        "connect-src 'self'",
        "form-action 'self' " + authOrigin,
        "frame-ancestors " + (logout ? authOrigin : "'none'"),
        "base-uri 'self'",
        "object-src 'none'");
    await next();
});

app.UseStaticFiles();
// Die Schnittstelle antwortet mit dem reinen Statuscode, nur Seiten bekommen eine Fehlerseite.
app.UseWhen(c => !c.Request.Path.StartsWithSegments("/api"), z => z.UseStatusCodePagesWithReExecute("/fehler", "?code={0}"));
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapEingangApi();
app.MapAppApi();
app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();

app.Run();
