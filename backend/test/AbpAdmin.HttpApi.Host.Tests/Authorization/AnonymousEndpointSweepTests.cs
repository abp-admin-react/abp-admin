using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AbpAdmin.Authorization;

public class AnonymousEndpointSweepTests
{
    private static Task<WebApplication> HostTask => HostTestBed.HostTask;

    private sealed record EndpointInfo(string Template, string DisplayName);

    private static readonly HashSet<string> PreLoginPages =
    [
        "Account/Login", "Account/LoginWith2fa", "Account/LoginWithRecoveryCode",
        "Account/TwoFactorVerification", "Account/Lockout",
        "Account/ForgotPassword", "Account/PasswordResetLinkSent",
        "Account/ResetPassword", "Account/ResetPasswordConfirmation",
        "Account/Register", "Account/RegisterConfirmation", "Account/ConfirmEmail",
        "Account/LinkLogin", "Account/LinkLoginCallback",
        "Account/Logout", "Account/LoggedOut", "Account/AccessDenied",
    ];

    private static readonly IReadOnlyList<AllowedAnonymousArea> AllowedAnonymousAreas =
    [
        new(
            "OpenIddict 协议端点（登录/授权/登出自身；由 OpenIddictConnectEndpointsConvention 显式豁免，"
            + "路由由上游控制器 [Route] 钉死，模板恒定；authorize/callback 是外链登录回跳，同属登录链路）",
            e => e.Template is "connect/token" or "connect/authorize" or "connect/authorize/callback"
                 or "connect/endsession"),

        new(
            "健康检查探针（k8s/lb 探活不带凭据；NoExceptionDetails 已防异常回显）",
            e => e.Template is "health-status"),

        new(
            "ABP application-configuration / application-localization（前端登录页渲染需要，"
            + "由 PreLoginApiEndpointsConvention 豁免——10.6.1 控制器无授权标注，此前只是事实上匿名）",
            e => e.Template is "api/abp/application-configuration" or "api/abp/application-localization"),

        new(
            "ABP /Abp/*Script 脚本端点（登录页 LeptonXLite SSR 以 <script> 引用；默认拒绝下 302 到登录页，"
            + "浏览器按 MIME 拒执行——GUI 全量测试实锤。由 PreLoginApiEndpointsConvention 豁免。"
            + "数据面与已豁免的 JSON 端点同源：ConfigurationScript=application-configuration 的 $.extend 包装，"
            + "匿名视角只有匿名用户配置；LocalizationScript 经公开资源投影，只含公开文案"
            + "（不含管理内部模板与客户静态资源的数据库覆盖）；ServiceProxyScript 的 API 面"
            + "与仓库随附的 web/swagger.json 同构，无边际泄露）",
            e => e.Template is "Abp/ApplicationConfigurationScript"
                     or "Abp/ApplicationLocalizationScript"
                     or "Abp/ServiceProxyScript"),

        new(
            "ABP 租户解析端点（SPA 子域名租户同步与登录页「切换租户」匿名调用 by-name/by-id；"
            + "由 PreLoginApiEndpointsConvention 豁免——10.6.1 控制器无授权标注，默认拒绝下 "
            + "宿主对非 AJAX 请求 401→302 到 /Error，前端把解析失败误判成「租户不存在」）",
            e => e.Template.StartsWith("api/abp/multi-tenancy/tenants/by-", StringComparison.Ordinal)),

        new(
            "Account 登录链路 Razor Pages（登录/找回密码/注册确认/2FA/登出——认证发生之前就必须可达；"
            + "按实际页面路径登记，覆盖本地约定及 ABP 自带的 AllowAnonymous；"
            + "/Account/Manage 有显式授权，绝不在此列）",
            e => e.Template.StartsWith("Account/", StringComparison.OrdinalIgnoreCase)
                 && PreLoginPages.Contains(e.Template)),

#if DEBUG
        new(
            ".NET 11 调试构建的热重载脚本清单，仅匹配宿主的静态文件及指纹、压缩版本。",
            e => string.IsNullOrEmpty(e.DisplayName) &&
                 System.Text.RegularExpressions.Regex.IsMatch(
                     e.Template, @"^AbpAdmin\.HttpApi\.Host(?:\.[a-z0-9]{10})?\.modules\.json(?:\.gz)?$")),
#endif

        new(
            "wwwroot 静态资源（前端脚本/图片/样式，不含运行时数据；MapAbpStaticAssets 显式豁免，"
            + "含 .gz 预压缩产物。只认【无 DisplayName 的静态资源端点】——控制器动作绝不会以空显示名出现，"
            + "防止未来某个 /api/.../x.txt 接口蹭后缀匹配混进匿名面）",
            e => string.IsNullOrEmpty(e.DisplayName)
                 && (e.Template.StartsWith("libs/", StringComparison.OrdinalIgnoreCase)
                     || e.Template.StartsWith("images/", StringComparison.OrdinalIgnoreCase)
                     || HasStaticAssetExtension(e.Template))),

        new(
            "登录/注册前置流程（验证码、passkey 断言选项、邮箱/手机确认码、无密码登录、"
            + "自助注册开关查询）——认证发生之前就必须可达，属登录链路的一部分",
            e => e.Template is "api/app/captcha-image"
                     or "api/app/account-passkey/assertion-options"
                     or "api/app/account-pro/is-self-registration-enabled"
                     or "api/app/account-pro/send-email-confirmation-code"
                     or "api/app/account-pro/confirm-email"
                     or "api/app/account-pro/send-phone-number-confirmation-code"
                     or "api/app/account-pro/confirm-phone-number"
                     or "api/app/account-pro/send-passwordless-login-code"
                     or "api/app/account-pro/login-with-magic-link"),

        new(
            "Cookie 同意（未登录访客在登录页之前点同意，天然匿名）",
            e => e.Template is "api/app/cookie-consent/accept"),

        new(
            "令牌即凭据的下载（file-share 分享链接 / GDPR 个人数据包：一次性/不可猜 token "
            + "本身就是授权，与登录态无关。按承载类型的精确全名前缀匹配——这些动作同时挂在"
            + "常规控制器与 {controller=Home} 兜底路由两种形态上，按模板放行会放开整类路由）",
            e => e.DisplayName.StartsWith("AbpAdmin.Controllers.FileShareController.DownloadByTokenAsync", StringComparison.Ordinal)
                 || e.DisplayName.StartsWith("AbpAdmin.Controllers.GdprDownloadController.DownloadAsync", StringComparison.Ordinal)
                 || e.DisplayName.StartsWith("AbpAdmin.Files.FileShareAppService.DownloadByTokenAsync", StringComparison.Ordinal)
                 || e.DisplayName.StartsWith("AbpAdmin.Gdpr.GdprRequestAppService.DownloadAsync", StringComparison.Ordinal)),
        new(
            "TokenGateway: framework [AllowAnonymous] on GatewayControllerBase bypasses host OIDC FallbackPolicy; "
            + "app-level hb-/hbs- KeyStore auth applies. "
            + "api/auth/login = password -> session+hb-; "
            + "v1/models & v1/chat/completions = no Key => 401 (TokenGatewayTests.Invalid_or_missing_key); "
            + "api/wallet/balance|plans|orders|usage = Me()/ResolveAsync, no Key => 401; "
            + "notify/* = payment callback slots (501 stub until live); "
            + "simulate-paid = Development+Stub only else 404, still Me(); "
            + "qr.svg = stub QR for img tag, no auth, no secrets. "
            + "按控制器精确收窄（OCR test 修复）：本测试台账自立的规则是「匹配收窄到端点身份，不用"
            + "长得像的宽匹配」——此前整命名空间前缀放行，任何人在 TokenGateway 里新加/加错的 "
            + "[AllowAnonymous] 动作都会被静默豁免。AdminPlansController 走宿主权限位"
            + "（TokenGateway.Plans.Manage），不属于匿名面，不进本白名单。",
            e => e.DisplayName.StartsWith("AbpAdmin.TokenGateway.Http.AuthController.Login ", StringComparison.Ordinal)
                 || e.DisplayName.StartsWith("AbpAdmin.TokenGateway.Http.ChatController.", StringComparison.Ordinal)
                 || e.DisplayName.StartsWith("AbpAdmin.TokenGateway.Http.WalletController.", StringComparison.Ordinal)),

        new(
            "Collection channel notifications authenticate the original request with the configured provider verifier. "
            + "Unconfigured providers have no acceptance path.",
            e => e.Template == "api/collection/channel-notifications/{channel}/{merchantAccountId}"
                 && e.DisplayName.StartsWith(
                     "AbpAdmin.Collection.Http.CollectionChannelNotificationController.NotifyAsync ", StringComparison.Ordinal)),

        new(
            "Post-login account status (GetCurrentAccountStatusAsync): [AllowAnonymous] bypasses class-level "
            + "Users.Update so any signed-in user can call it; method checks CurrentUser.IsAuthenticated and "
            + "throws if anonymous. DTO is only ShouldChangePassword+Reason — no PII/secrets.",
            e => e.Template is "api/app/identity-user-admin/current-account-status"),

    ];

    private static readonly string[] MustBeAnonymousTemplates =
    [
        "connect/token",
        "connect/authorize",
        "connect/endsession",
        "Account/Login",
        "Account/ForgotPassword",
        "Account/PasswordResetLinkSent",
        "Account/ResetPassword",
        "Account/ResetPasswordConfirmation",
        "api/abp/application-configuration",
        "api/abp/application-localization",
        "api/app/captcha-image",
        "api/abp/multi-tenancy/tenants/by-name/{name}",
        "api/abp/multi-tenancy/tenants/by-id/{id}",
        "Abp/ApplicationConfigurationScript",
        "Abp/ApplicationLocalizationScript",
        "Abp/ServiceProxyScript",
    ];

    [Theory]
    [InlineData("AuthController.Login", true)]
    [InlineData("AuthController.LoginV2", false)]
    [InlineData("AuthController.LoginCallback", false)]
    [InlineData("AdminPlansController.Login", false)]
    public void Token_gateway_only_allows_the_registered_login_action(string action, bool allowed)
    {
        var endpoint = new EndpointInfo("api/auth/login", $"AbpAdmin.TokenGateway.Http.{action} (AbpAdmin.TokenGateway)");
        AllowedAnonymousAreas.Any(area => area.Matches(endpoint)).ShouldBe(allowed);
    }

    [RequiresHostDatabaseFact]
    public async Task FallbackPolicy_Should_Require_Authenticated_User()
    {
        var app = await HostTask;
        var options = app.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        var fallback = options.FallbackPolicy;
        fallback.ShouldNotBeNull(
            "宿主必须配置 FallbackPolicy（默认拒绝），否则任何缺授权元数据的端点（含未来模块升级引入的）"
            + "都会退回匿名可达——SettingUi 裸奔事件正是这个形状。");

        fallback.Requirements
            .ShouldContain(r => r is DenyAnonymousAuthorizationRequirement,
                "FallbackPolicy 必须至少要求已认证（RequireAuthenticatedUser）。");
    }

    [RequiresHostDatabaseFact]
    public async Task Every_Anonymous_Endpoint_Must_Be_Declared_In_The_Allowlist()
    {
        var app = await HostTask;

        var offenders = new List<string>();

        foreach (var endpoint in AllRouteEndpoints(app))
        {
            if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() == null)
            {
                continue;
            }

            var info = new EndpointInfo(TemplateOf(endpoint), endpoint.DisplayName ?? string.Empty);
            if (AllowedAnonymousAreas.All(area => !area.Matches(info)))
            {
                offenders.Add($"{info.Template}  [{info.DisplayName}]");
            }
        }

        offenders.ShouldBeEmpty(
            "以下端点声明了匿名可达（IAllowAnonymous）但不在白名单：\n" + string.Join("\n", offenders) +
            "\n\n要么是新增的匿名端点未登记（在 AllowedAnonymousAreas 补条目并写明理由），" +
            "要么是有人误加了 [AllowAnonymous]（删掉它）。");
    }

    [RequiresHostDatabaseFact]
    public async Task Login_Flow_Endpoints_Must_Actually_Be_Anonymous()
    {
        var app = await HostTask;
        var byTemplate = AllRouteEndpoints(app)
            .GroupBy(TemplateOf)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var broken = new List<string>();

        foreach (var template in MustBeAnonymousTemplates)
        {
            if (!byTemplate.TryGetValue(template, out var endpoints))
            {
                broken.Add($"{template}：端点表中不存在（路由消失或改路径）");
                continue;
            }

            if (endpoints.All(e => e.Metadata.GetMetadata<IAllowAnonymous>() == null))
            {
                var filter = endpoints
                    .SelectMany(e => e.Metadata)
                    .FirstOrDefault(m => m.GetType().Name == "AllowAnonymousFilter");
                var interfaces = filter != null
                    ? string.Join(", ", filter.GetType().GetInterfaces().Select(i => i.Name))
                    : "(no filter found)";
                broken.Add(
                    $"{template}：存在但没有匿名元数据。AllowAnonymousFilter 接口集：[{interfaces}]");
            }
        }

        broken.ShouldBeEmpty(
            "登录链路端点失去匿名可达性，登录/登出会直接被默认拒绝拦断：\n" + string.Join("\n", broken));
    }

    [RequiresHostDatabaseFact]
    public async Task Endpoint_Table_Should_Be_Initialized_Not_Vacuously_Empty()
    {
        var app = await HostTask;
        var templates = AllRouteEndpoints(app).Select(TemplateOf).ToHashSet();

        templates.Count.ShouldBeGreaterThan(200,
            $"端点表只有 {templates.Count} 条，宿主初始化大概率没跑完整（ABP 宿主通常数百条）。");

        templates.ShouldContain("health-status",
            "/health-status 不在端点表里：健康检查端点由模块初始化挂载，缺了它说明本测试的初始化不完整。");
    }

    private static IEnumerable<RouteEndpoint> AllRouteEndpoints(WebApplication app)
    {
        var dataSource = app.Services.GetRequiredService<EndpointDataSource>();
        return dataSource.Endpoints.OfType<RouteEndpoint>();
    }

    private static string TemplateOf(RouteEndpoint endpoint)
    {
        return endpoint.RoutePattern.RawText?.TrimStart('/') ?? string.Empty;
    }

    private static bool HasStaticAssetExtension(string template)
    {
        return template.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".css", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".js.gz", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".css.gz", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".woff", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".woff2", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".map", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record AllowedAnonymousArea(string Reason, Func<EndpointInfo, bool> Matches);
}
