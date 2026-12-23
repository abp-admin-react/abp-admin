using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AbpAdmin.Pages.Account;

/// <summary>覆盖 ABP 自带的本地与外部注册入口。会员使用独立站点，不在这里创建 IdentityUser。</summary>
[AllowAnonymous]
public class AbpAdminRegisterModel : PageModel
{
    public IActionResult OnGet() => NotFound();
    public IActionResult OnPost() => NotFound();
}
