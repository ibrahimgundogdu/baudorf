using System.ComponentModel.DataAnnotations;
using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Baudorf.Auth.Pages.Admin.Users;

public class DetailModel(
    UserManager<BaudorfUser> userManager,
    AdminUserService admin,
    IClientCatalog clients,
    IOptions<SecurityOptions> security) : AdminPageModel(userManager)
{
    [BindProperty(SupportsGet = true)] public string Id { get; set; } = string.Empty;

    [BindProperty] public ProfileInput Profile { get; set; } = new();
    [BindProperty] public Dictionary<string, string[]> Roles { get; set; } = new();
    [BindProperty] public bool IdAdmin { get; set; }

    public BaudorfUser Target { get; private set; } = null!;
    public bool TargetIsIdAdmin { get; private set; }
    public bool IsSelf => Target.Id == Me.Id;
    public bool Gesperrt => Target.LockoutEnd is { } e && e > DateTimeOffset.UtcNow;
    public int Sessions { get; private set; }
    public List<LoginEvent> Logins { get; private set; } = [];
    public List<AuditEvent> Audit { get; private set; } = [];
    public IReadOnlyList<ClientApp> Apps => clients.All;
    public IReadOnlyCollection<string> TwoFactorRoles => security.Value.TwoFactorRequiredRoles;
    public string? Error { get; private set; }

    public class ProfileInput
    {
        [StringLength(80)] public string? Vorname { get; set; }
        [StringLength(80)] public string? Nachname { get; set; }

        [Required(ErrorMessage = "Bitte geben Sie eine E-Mail-Adresse ein.")]
        [EmailAddress(ErrorMessage = "Bitte geben Sie eine gültige E-Mail-Adresse ein.")]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;
    }

    public bool HasRole(string clientId, string role) =>
        Target.AppRollen.Any(r => r.ClientId == clientId && r.Rolle == role);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await LoadAsync(ct)) return NotFound();
        Profile = new ProfileInput { Vorname = Target.Vorname, Nachname = Target.Nachname, Email = Target.Email ?? "" };
        return Page();
    }

    public async Task<IActionResult> OnPostProfileAsync(CancellationToken ct)
    {
        if (!await LoadAsync(ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        return Done(await admin.UpdateProfileAsync(Me, Target, Profile.Vorname, Profile.Nachname, Profile.Email, ct),
            Sprache.T("Profil gespeichert.", "Profile saved."));
    }

    public async Task<IActionResult> OnPostRolesAsync(CancellationToken ct)
    {
        if (!await LoadAsync(ct)) return NotFound();
        return Done(await admin.SetRolesAsync(Me, Target, Roles, IdAdmin, ct), Sprache.T("Rollen gespeichert.", "Roles saved."));
    }

    public async Task<IActionResult> OnPostLockAsync(CancellationToken ct) =>
        await LoadAsync(ct) ? Done(await admin.LockAsync(Me, Target, ct), Sprache.T("Konto gesperrt und überall abgemeldet.", "Account locked and signed out everywhere.")) : NotFound();

    public async Task<IActionResult> OnPostUnlockAsync(CancellationToken ct) =>
        await LoadAsync(ct) ? Done(await admin.UnlockAsync(Me, Target, ct), Sprache.T("Konto entsperrt.", "Account unlocked.")) : NotFound();

    public async Task<IActionResult> OnPostResetTwoFactorAsync(CancellationToken ct) =>
        await LoadAsync(ct) ? Done(await admin.ResetTwoFactorAsync(Me, Target, ct), Sprache.T("Authenticator entfernt. Das Konto wurde abgemeldet.", "Authenticator removed. The account has been signed out.")) : NotFound();

    public async Task<IActionResult> OnPostEndSessionsAsync(CancellationToken ct) =>
        await LoadAsync(ct) ? Done(await admin.EndSessionsAsync(Me, Target, ct), Sprache.T("Alle Sitzungen beendet.", "All sessions ended.")) : NotFound();

    public async Task<IActionResult> OnPostDeleteAsync(CancellationToken ct)
    {
        if (!await LoadAsync(ct)) return NotFound();
        var name = Target.AnzeigeName;
        var result = await admin.DeleteAsync(Me, Target, ct);
        if (!result.Ok) return Done(result, "");
        Status = Sprache.T($"Konto „{name}“ wurde gelöscht.", $"Account “{name}” has been deleted.");
        return RedirectToPage("./Index");
    }

    private IActionResult Done(AdminUserService.Result result, string ok)
    {
        if (result.Ok) Status = ok; else StatusError = result.Error;
        return RedirectToPage(new { id = Id });
    }

    private async Task<bool> LoadAsync(CancellationToken ct)
    {
        var target = await admin.FindAsync(Id, ct);
        if (target is null) return false;
        Target = target;
        TargetIsIdAdmin = await admin.IsIdAdminAsync(Id, ct);
        Sessions = await admin.ActiveSessionCountAsync(Id, ct);
        Logins = await admin.RecentLoginsAsync(Id, ct: ct);
        Audit = await admin.RecentAuditAsync(Id, ct: ct);
        ViewData["Title"] = target.AnzeigeName;
        return true;
    }
}
