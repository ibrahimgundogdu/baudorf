using Baudorf.Auth.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Baudorf.Auth.Pages.Account.Manage;

/// <summary>Neue Wiederherstellungscodes erzeugen (alte werden ungültig).</summary>
public class RecoveryCodesModel(UserManager<BaudorfUser> userManager, ILogger<RecoveryCodesModel> logger) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("./Index");

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToPage("./Index");

        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        logger.LogInformation("Neue Wiederherstellungscodes erzeugt: {UserId}", user.Id);
        TempData["RecoveryCodes"] = string.Join(' ', codes ?? []);
        return RedirectToPage("./ShowRecoveryCodes");
    }
}
