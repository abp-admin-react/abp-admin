using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Account.Web.Pages.Account;

namespace AbpAdmin.Pages.Account;

[Authorize]
public class LinkLoginModel : AccountPageModel
{
    private static readonly HashSet<string> AllowedProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "GitHub",
        "Microsoft",
        "Weixin",
        "Google"
    };

    [BindProperty]
    public string? Provider { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public virtual async Task<IActionResult> OnGetAsync()
    {
        return await RedirectSafelyAsync(ReturnUrl ?? "~/");
    }

    public virtual IActionResult OnPost()
    {
        if (string.IsNullOrWhiteSpace(Provider) || !AllowedProviders.Contains(Provider))
        {
            return LocalRedirect("~/");
        }

        var redirectUrl = Url.Page("./LinkLogin", pageHandler: "Callback", values: new { ReturnUrl });
        var properties = SignInManager.ConfigureExternalAuthenticationProperties(Provider, redirectUrl);
        return Challenge(properties, Provider);
    }

    public virtual async Task<IActionResult> OnGetCallbackAsync()
    {
        var info = await SignInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            return await RedirectSafelyAsync(ReturnUrl ?? "~/");
        }

        var user = await UserManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        var result = await UserManager.AddLoginAsync(user, info);
        if (!result.Succeeded && result.Errors.All(e => e.Code != "LoginAlreadyAssociated"))
        {
            Alerts.Danger(string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        return await RedirectSafelyAsync(ReturnUrl ?? "~/");
    }
}
