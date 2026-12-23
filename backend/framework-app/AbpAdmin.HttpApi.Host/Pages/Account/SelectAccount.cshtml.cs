using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Account.Web.Pages.Account;

namespace AbpAdmin.Pages.Account;

[Authorize]
public class SelectAccountModel : AccountPageModel
{
    [BindProperty(SupportsGet = true)]
    public string? RedirectUri { get; set; }

    public string? CurrentUserName { get; private set; }

    public string? CurrentUserEmail { get; private set; }

    public virtual async Task<IActionResult> OnGetAsync()
    {
        if (!IsSafeRedirectUri())
        {
            return Redirect("~/");
        }

        var user = await UserManager.GetUserAsync(User);
        if (user == null)
        {
            return Redirect(RedirectUri!);
        }

        CurrentUserName = user.UserName;
        CurrentUserEmail = user.Email;
        return Page();
    }

    public virtual async Task<IActionResult> OnPostAsync(string action)
    {
        if (!IsSafeRedirectUri())
        {
            return Redirect("~/");
        }

        if (action == "Switch")
        {
            await SignInManager.SignOutAsync();
        }

        return Redirect(RedirectUri!);
    }

    private bool IsSafeRedirectUri()
    {
        if (string.IsNullOrWhiteSpace(RedirectUri))
        {
            return false;
        }

        return RedirectUri.StartsWith("/connect/authorize", StringComparison.OrdinalIgnoreCase)
               && !RedirectUri.Contains("://", StringComparison.Ordinal)
               && !RedirectUri.StartsWith("//", StringComparison.Ordinal);
    }
}
