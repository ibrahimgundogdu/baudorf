using System.ComponentModel.DataAnnotations;
using Baudorf.Auth.Data;
using Baudorf.Auth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Baudorf.Auth.Pages.Admin.Users;

public class InviteModel(
    UserManager<BaudorfUser> userManager,
    AdminUserService admin,
    IClientCatalog clients,
    IOptions<SecurityOptions> security) : AdminPageModel(userManager)
{
    [BindProperty, StringLength(80)] public string? Vorname { get; set; }
    [BindProperty, StringLength(80)] public string? Nachname { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Bitte geben Sie eine E-Mail-Adresse ein.")]
    [EmailAddress(ErrorMessage = "Bitte geben Sie eine gültige E-Mail-Adresse ein.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [BindProperty] public Dictionary<string, string[]> Roles { get; set; } = new();
    [BindProperty] public bool IdAdmin { get; set; }

    public IReadOnlyList<ClientApp> Apps => clients.All;
    public IReadOnlyCollection<string> TwoFactorRoles => security.Value.TwoFactorRequiredRoles;
    public string? Error { get; private set; }
    public string? ExistingId { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        var r = await admin.InviteAsync(Me, Vorname, Nachname, Email, Roles, IdAdmin, ct);
        if (!r.Ok) { Error = r.Error; ExistingId = r.UserId; return Page(); }
        if (r.Error is not null) StatusError = r.Error;
        else Status = Sprache.T($"Einladung an {Email.Trim()} versendet.", $"Invitation sent to {Email.Trim()}.");
        return RedirectToPage("./Detail", new { id = r.UserId });
    }

    public bool Checked(string clientId, string role) =>
        Roles.TryGetValue(clientId, out var v) && v.Contains(role);
}
