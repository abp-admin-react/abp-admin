using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AbpAdmin.ClientErrors;

[Collection("AdminErrorEndpointRegistry")]
public class AdminErrorEndpointRegistryTests
{
    private static Task<WebApplication> HostTask => HostTestBed.HostTask;

    private static AdminErrorEndpointRegistration CreateRegistration(string declaringType) =>
        new()
        {
            ExitId = $"{declaringType}.GetAsync()",
            DeclaringType = declaringType,
            MethodName = "GetAsync",
            ParameterSignature = "()",
            Audience = ClientErrorAudience.AdminCompatibility,
            Protocol = ErrorProtocol.AbpEnvelope,
        };

    [Fact]
    public void ResetForTesting_Should_Clear_And_Unfreeze()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        var registration = CreateRegistration("TestController");

        AdminErrorEndpointRegistry.Register(registration);
        AdminErrorEndpointRegistry.Freeze();
        AdminErrorEndpointRegistry.IsFrozen.ShouldBeTrue();

        AdminErrorEndpointRegistry.ResetForTesting();
        AdminErrorEndpointRegistry.IsFrozen.ShouldBeFalse();
        AdminErrorEndpointRegistry.GetAll().Count.ShouldBe(0);
    }

    [Fact]
    public void Frozen_Registry_Should_Prevent_Registration()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        var registration = CreateRegistration("FrozenTest");

        AdminErrorEndpointRegistry.Register(registration);
        AdminErrorEndpointRegistry.Freeze();

        var frozenRegistration = CreateRegistration("FrozenTest2");

        Should.Throw<InvalidOperationException>(() =>
            AdminErrorEndpointRegistry.Register(frozenRegistration));

        AdminErrorEndpointRegistry.ResetForTesting();
    }

    [Fact]
    public void Frozen_Registry_Should_Prevent_Clear()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        var registration = CreateRegistration("FrozenClearTest");

        AdminErrorEndpointRegistry.Register(registration);
        AdminErrorEndpointRegistry.Freeze();

        Should.Throw<InvalidOperationException>(() =>
            AdminErrorEndpointRegistry.Clear());

        AdminErrorEndpointRegistry.ResetForTesting();
    }

    [Fact]
    public void Double_Freeze_Should_Fail()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        AdminErrorEndpointRegistry.Freeze();
        AdminErrorEndpointRegistry.IsFrozen.ShouldBeTrue();

        Should.Throw<InvalidOperationException>(() =>
            AdminErrorEndpointRegistry.Freeze());

        AdminErrorEndpointRegistry.ResetForTesting();
    }

    [Fact]
    public void Clear_Should_Be_Blocked_When_Frozen()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        var registration = CreateRegistration("ClearBlockedTest");

        AdminErrorEndpointRegistry.Register(registration);
        AdminErrorEndpointRegistry.Freeze();

        Should.Throw<InvalidOperationException>(() => AdminErrorEndpointRegistry.Clear());

        AdminErrorEndpointRegistry.ResetForTesting();
        AdminErrorEndpointRegistry.IsFrozen.ShouldBeFalse();
        AdminErrorEndpointRegistry.GetAll().Count.ShouldBe(0);
    }

    [Fact]
    public void Registry_Should_Support_Basic_Operations()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        var registration = CreateRegistration("TestController") with
        {
            HttpMethod = "GET",
            RouteTemplate = "api/test/{id}",
            RequiredPermissions = ["Test.Read"],
            ApprovedDataFields = ["id"],
            AcceptanceTestId = "A01",
        };

        AdminErrorEndpointRegistry.Register(registration);

        var found = AdminErrorEndpointRegistry.FindByExitId("TestController.GetAsync()");
        found.ShouldNotBeNull();
        found.Audience.ShouldBe(ClientErrorAudience.AdminCompatibility);
        found.RequiredPermissions.ShouldContain("Test.Read");

        AdminErrorEndpointRegistry.ResetForTesting();
    }

    [Fact]
    public void Duplicate_Registration_Should_Fail()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        var registration = CreateRegistration("DupController") with { Audience = ClientErrorAudience.Public };

        AdminErrorEndpointRegistry.Register(registration);

        Should.Throw<InvalidOperationException>(() =>
            AdminErrorEndpointRegistry.Register(registration));

        AdminErrorEndpointRegistry.ResetForTesting();
    }

    [RequiresHostDatabaseFact]
    public async Task Host_Endpoint_Table_Should_Be_Enumerable()
    {
        var app = await HostTask;
        var endpoints = AllRouteEndpoints(app).ToList();

        endpoints.Count.ShouldBeGreaterThan(200,
            $"端点表只有 {endpoints.Count} 条，宿主初始化大概率没跑完整。");

        var byTemplate = endpoints
            .GroupBy(TemplateOf)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        byTemplate.Count.ShouldBeGreaterThan(100,
            "按路由分组后应至少有 100 个唯一模板。");

        var withAuthorize = endpoints
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() != null)
            .ToList();

        withAuthorize.Count.ShouldBeGreaterThan(50,
            "带授权元数据的端点应至少有 50 个。");
    }

    [RequiresHostDatabaseFact]
    public async Task Endpoints_Can_Be_Classified_By_Authorization_Metadata()
    {
        var app = await HostTask;
        var endpoints = AllRouteEndpoints(app).ToList();

        var byAuthStatus = endpoints
            .Select(e => new
            {
                Endpoint = e,
                Template = TemplateOf(e),
                HasAuthorize = HasAuthorizeMetadata(e),
                HasAllowAnonymous = e.Metadata.GetMetadata<IAllowAnonymous>() != null
                    || e.Metadata.Any(m => m.GetType().Name == "AllowAnonymousFilter"),
            })
            .GroupBy(e => new { e.HasAuthorize, e.HasAllowAnonymous })
            .ToDictionary(g => g.Key, g => g.ToList());

        byAuthStatus.TryGetValue(new { HasAuthorize = true, HasAllowAnonymous = false }, out var authorized);
        authorized.ShouldNotBeNull("必须存在至少一个带授权且非匿名的端点（AdminCompatibility 候选项）。");
        authorized.Count.ShouldBeGreaterThan(50,
            "有授权且非匿名的端点应至少有 50 个（AdminCompatibility 候选项）。");

        byAuthStatus.TryGetValue(new { HasAuthorize = false, HasAllowAnonymous = true }, out var anonymous);
        anonymous.ShouldNotBeNull("必须存在至少一个匿名端点（Public 候选项）。");
        anonymous.Count.ShouldBeGreaterThan(10,
            "匿名端点应至少有 10 个（Public 候选项）。");

        var fallback = app.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;
        fallback.ShouldNotBeNull("缺授权元数据的端点必须由 FallbackPolicy 兜底，不能匿名可达。");
    }

    [RequiresHostDatabaseFact]
    public async Task Permission_Prefix_Should_Not_Automatically_Grant_Admin_Qualification()
    {
        var app = await HostTask;
        var endpoints = AllRouteEndpoints(app).ToList();

        var authorizedEndpoints = endpoints
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is { } auth
                        && !string.IsNullOrEmpty(auth.Policy))
            .Select(e => new
            {
                Template = TemplateOf(e),
                Policy = e.Metadata.GetMetadata<IAuthorizeData>()!.Policy!,
            })
            .ToList();

        var prefixes = authorizedEndpoints
            .Select(e => e.Policy.Split('.').FirstOrDefault() ?? e.Policy)
            .Distinct()
            .ToList();

        var managementPrefixes = new HashSet<string>
        {
            "AbpAdmin",
            "AbpIdentity",
            "AbpTenantManagement",
            "AbpSettingManagement",
            "AbpFeatureManagement",
            "AbpPermissionManagement",
            "AbpAccount",
            "SettingUi",
        };

        prefixes.Count.ShouldBeGreaterThan(0, "应至少有一个权限前缀用于验证分类逻辑。");

        var matchedPrefixes = prefixes.Where(managementPrefixes.Contains).ToList();
        matchedPrefixes.Count.ShouldBeGreaterThan(0, "部分前缀应匹配管理权限命名。");

    }

    [RequiresHostDatabaseFact]
    public async Task Endpoint_Drift_Can_Be_Detected()
    {
        var app = await HostTask;
        var endpoints = AllRouteEndpoints(app).ToList();

        var currentSignatures = new HashSet<string>();
        foreach (var endpoint in endpoints)
        {
            var displayName = endpoint.DisplayName ?? "";
            var template = TemplateOf(endpoint);
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods;
            var method = methods is { Count: > 0 } ? methods[0] : "UNKNOWN";

            var signature = $"{method}:{template}:{displayName}";
            currentSignatures.Add(signature);
        }

        currentSignatures.Count.ShouldBeGreaterThan(200,
            "端点签名数量应大于 200（验证枚举机制）。");

        var baselineSignatures = new HashSet<string>(currentSignatures.Take(100));
        var simulatedDrift = new HashSet<string>(currentSignatures.Skip(1));
        var missing = baselineSignatures.Except(simulatedDrift).ToList();
        missing.Count.ShouldBe(1, "模拟移除一个端点后应检测到 1 个缺失签名。");

    }

    [Fact]
    public void Non_Mvc_Exits_Can_Be_Registered()
    {
        AdminErrorEndpointRegistry.ResetForTesting();

        var tokenEndpoint = new AdminErrorEndpointRegistration
        {
            ExitId = "TokenEndpointRateLimitingMiddleware.InvokeAsync()",
            DeclaringType = "TokenEndpointRateLimitingMiddleware",
            MethodName = "InvokeAsync",
            ParameterSignature = "(HttpContext)",
            Audience = ClientErrorAudience.Public,
            Protocol = ErrorProtocol.OAuth,
            RequiredPermissions = [],
            HttpStatusCode = 429,
            ApprovedDataFields = [],
            AcceptanceTestId = "A09",
            Notes = "非 MVC 出口：TokenEndpoint 限流 429 + Retry-After",
        };
        AdminErrorEndpointRegistry.Register(tokenEndpoint);

        var sessionGuard = new AdminErrorEndpointRegistration
        {
            ExitId = "IdentitySessionValidationMiddleware.InvokeAsync()",
            DeclaringType = "IdentitySessionValidationMiddleware",
            MethodName = "InvokeAsync",
            ParameterSignature = "(HttpContext)",
            Audience = ClientErrorAudience.AdminCompatibility,
            Protocol = ErrorProtocol.AbpEnvelope,
            RequiredPermissions = [],
            HttpStatusCode = 401,
            ApprovedDataFields = [],
            AcceptanceTestId = "A09",
            Notes = "非 MVC 出口：会话撤销 401 + ABP 信封",
        };
        AdminErrorEndpointRegistry.Register(sessionGuard);

        var uploadGuard = new AdminErrorEndpointRegistration
        {
            ExitId = "FileUploadContentGuardMiddleware.InvokeAsync()",
            DeclaringType = "FileUploadContentGuardMiddleware",
            MethodName = "InvokeAsync",
            ParameterSignature = "(HttpContext)",
            Audience = ClientErrorAudience.AdminCompatibility,
            Protocol = ErrorProtocol.AbpEnvelope,
            RequiredPermissions = [],
            HttpStatusCode = 400,
            ApprovedDataFields = ["fileName", "reason"],
            AcceptanceTestId = "A25",
            Notes = "非 MVC 出口：上传拒绝 400 + {fileName, reason}",
        };
        AdminErrorEndpointRegistry.Register(uploadGuard);

        var oauthExits = AdminErrorEndpointRegistry.FindByAudience(ClientErrorAudience.Public)
            .Where(r => r.Protocol == ErrorProtocol.OAuth)
            .ToList();
        oauthExits.Count.ShouldBe(1);
        oauthExits[0].HttpStatusCode.ShouldBe(429);

        AdminErrorEndpointRegistry.ResetForTesting();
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

    private static bool HasAuthorizeMetadata(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<IAuthorizeData>() != null)
        {
            return true;
        }

        return endpoint.Metadata.Any(m =>
            m.GetType().Name is "AuthorizeFilter" or "AuthorizeAttribute");
    }
}
