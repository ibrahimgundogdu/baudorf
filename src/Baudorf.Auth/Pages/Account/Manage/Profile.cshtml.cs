using Baudorf.Auth.Services;
using System.ComponentModel.DataAnnotations;
using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account.Manage;

public class ProfileModel(UserManager<BaudorfUser> userManager, SignInManager<BaudorfUser> signInManager) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();

    public class InputModel
    {
        [Required(ErrorMessage = "Bitte geben Sie Ihren Vornamen ein.")]
        [StringLength(80)]
        public string Vorname { get; set; } = string.Empty;

        [Required(ErrorMessage = "Bitte geben Sie Ihren Nachnamen ein.")]
        [StringLength(80)]
        public string Nachname { get; set; } = string.Empty;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        Input = new InputModel { Vorname = user.Vorname ?? "", Nachname = user.Nachname ?? "" };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!ModelState.IsValid) return Page();

        user.Vorname = Input.Vorname.Trim();
        user.Nachname = Input.Nachname.Trim();
        await userManager.UpdateAsync(user);
        await signInManager.RefreshSignInAsync(user);

        TempData["Status"] = Sprache.T("Ihr Profil wurde gespeichert. Die Anwendungen übernehmen den Namen bei der nächsten Anmeldung.", "Your profile has been saved. The applications will use the new name the next time you sign in.");
        return RedirectToPage("./Index");
    }
}
