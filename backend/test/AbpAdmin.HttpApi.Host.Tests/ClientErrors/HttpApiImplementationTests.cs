using System;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.HttpApi.ClientErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;
using Xunit;

namespace AbpAdmin.ClientErrors;

public class AdminErrorEligibilityResolverTests
{
    private readonly AdminErrorEligibilityResolver _resolver = new();

    [Fact]
    public async Task Resolve_Should_Reject_Null_Context()
    {
        await Should.ThrowAsync<ArgumentNullException>(() => _resolver.ResolveAsync(null!));
    }

    [Fact]
    public async Task Resolve_Should_Return_False_When_HttpContext_Null()
    {
        var context = new AdminErrorEligibilityContext
        {
            HttpContext = null,
            EndpointRegistration = CreateRegistration(),
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeFalse();
        result.DegradeReason.ShouldBe(AdminEligibilityDegradeReason.EligibilityQueryFailed);
    }

    [Fact]
    public async Task Resolve_Should_Return_False_When_Registration_Null()
    {
        var context = new AdminErrorEligibilityContext
        {
            HttpContext = CreateHttpContext(),
            EndpointRegistration = null,
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeFalse();
        result.DegradeReason.ShouldBe(AdminEligibilityDegradeReason.NotRegistered);
    }

    [Fact]
    public async Task Resolve_Should_Return_False_When_Not_AdminCompatibility()
    {
        var context = new AdminErrorEligibilityContext
        {
            HttpContext = CreateHttpContext(),
            EndpointRegistration = CreateRegistration() with { Audience = ClientErrorAudience.Public },
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeFalse();
        result.DegradeReason.ShouldBe(AdminEligibilityDegradeReason.NotDeclaredAdminCompatibility);
    }

    [Fact]
    public async Task Resolve_Should_Return_False_When_Unauthenticated()
    {
        var context = new AdminErrorEligibilityContext
        {
            HttpContext = CreateHttpContext(authenticated: false),
            EndpointRegistration = CreateRegistration(),
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeFalse();
        result.DegradeReason.ShouldBe(AdminEligibilityDegradeReason.Unauthenticated);
    }

    [Fact]
    public async Task Resolve_Should_Return_True_When_Valid_Admin_Compatibility()
    {
        var context = new AdminErrorEligibilityContext
        {
            HttpContext = CreateHttpContext(authenticated: true),
            EndpointRegistration = CreateRegistration(),
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeTrue();
        result.DegradeReason.ShouldBeNull();
    }

    [Fact]
    public async Task Resolve_Should_Return_False_When_Session_Or_Tenant_Not_Ready()
    {
        var httpContext = CreateHttpContext(authenticated: true);
        var services = new ServiceCollection();
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.TenantId.Returns(Guid.NewGuid());
        var tenant = Substitute.For<ICurrentTenant>();
        tenant.IsAvailable.Returns(false);
        services.AddSingleton(user);
        services.AddSingleton(tenant);
        httpContext.RequestServices = services.BuildServiceProvider();

        var context = new AdminErrorEligibilityContext
        {
            HttpContext = httpContext,
            EndpointRegistration = CreateRegistration(),
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeFalse();
        result.DegradeReason.ShouldBe(AdminEligibilityDegradeReason.SessionOrTenantNotReady);
    }

    [Fact]
    public async Task Resolve_Should_Return_False_When_Permission_Checker_Missing()
    {
        var httpContext = CreateHttpContext(authenticated: true);
        httpContext.RequestServices = new ServiceCollection().BuildServiceProvider();

        var context = new AdminErrorEligibilityContext
        {
            HttpContext = httpContext,
            EndpointRegistration = CreateRegistration() with { RequiredPermissions = ["Test.Read"] },
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeFalse();
        result.DegradeReason.ShouldBe(AdminEligibilityDegradeReason.EligibilityQueryFailed);
    }

    [Fact]
    public async Task Resolve_Should_Return_False_When_Permission_Denied()
    {
        var httpContext = CreateHttpContext(authenticated: true);
        var services = new ServiceCollection();
        services.AddSingleton<IPermissionChecker>(new DenyAllPermissionChecker());
        httpContext.RequestServices = services.BuildServiceProvider();

        var context = new AdminErrorEligibilityContext
        {
            HttpContext = httpContext,
            EndpointRegistration = CreateRegistration() with { RequiredPermissions = ["Test.Read"] },
        };

        var result = await _resolver.ResolveAsync(context);

        result.IsEligible.ShouldBeFalse();
        result.DegradeReason.ShouldBe(AdminEligibilityDegradeReason.PermissionDenied);
    }

    private static AdminErrorEndpointRegistration CreateRegistration()
    {
        return new AdminErrorEndpointRegistration
        {
            ExitId = "TestController.Test()",
            DeclaringType = "TestController",
            MethodName = "Test",
            ParameterSignature = "()",
            Audience = ClientErrorAudience.AdminCompatibility,
            Protocol = ErrorProtocol.AbpEnvelope,
        };
    }

    private static DefaultHttpContext CreateHttpContext(bool authenticated = true)
    {
        var httpContext = new DefaultHttpContext();
        if (authenticated)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "user-id"),
            }, "Test"));
        }
        return httpContext;
    }

    private sealed class DenyAllPermissionChecker : IPermissionChecker
    {
        public Task<bool> IsGrantedAsync(string name) => Task.FromResult(false);

        public Task<bool> IsGrantedAsync(ClaimsPrincipal? claimsPrincipal, string name) => Task.FromResult(false);

        public Task<MultiplePermissionGrantResult> IsGrantedAsync(params string[] names)
            => throw new NotSupportedException();

        public Task<MultiplePermissionGrantResult> IsGrantedAsync(
            ClaimsPrincipal? claimsPrincipal,
            params string[] names)
            => throw new NotSupportedException();
    }
}

public class ClientErrorProtocolAdapterTests
{
    [Fact]
    public void OAuth_Adapter_Should_Have_Correct_Protocol()
    {
        var adapter = new OAuthErrorProtocolAdapter();
        adapter.Protocol.ShouldBe(ErrorProtocol.OAuth);
    }

    [Fact]
    public void Abp_Adapter_Should_Have_Correct_Protocol()
    {
        var adapter = new AbpEnvelopeProtocolAdapter();
        adapter.Protocol.ShouldBe(ErrorProtocol.AbpEnvelope);
    }

    [Fact]
    public void SignalR_Adapter_Should_Have_Correct_Protocol()
    {
        var adapter = new SignalRProtocolAdapter();
        adapter.Protocol.ShouldBe(ErrorProtocol.SignalR);
    }

    [Fact]
    public void OAuth_Adapter_Should_Reject_Null_HttpContext()
    {
        var adapter = new OAuthErrorProtocolAdapter();

        var ex = Should.Throw<AggregateException>(() =>
            adapter.TryWriteProtocolErrorAsync(null!, CreateProjection(), default).Wait());

        ex.InnerException.ShouldBeOfType<ArgumentNullException>();
    }

    [Fact]
    public void OAuth_Adapter_Should_Reject_Null_Projection()
    {
        var adapter = new OAuthErrorProtocolAdapter();
        var httpContext = new DefaultHttpContext();

        var ex = Should.Throw<AggregateException>(() =>
            adapter.TryWriteProtocolErrorAsync(httpContext, null!, default).Wait());

        ex.InnerException.ShouldBeOfType<ArgumentNullException>();
    }

    [Fact]
    public async Task OAuth_Adapter_Should_Write_For_Api_Path_When_Invoked()
    {
        var adapter = new OAuthErrorProtocolAdapter();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/test";

        var result = await adapter.TryWriteProtocolErrorAsync(httpContext, CreateProjection());

        result.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(500);
    }

    [Fact]
    public async Task OAuth_Adapter_Should_Handle_Connect_Path()
    {
        var adapter = new OAuthErrorProtocolAdapter();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/connect/authorize";

        var projection = new ClientErrorHttpProjection
        {
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.AuthenticationRequired,
                Kind = PublicErrorKind.Authentication,
                Message = "Test message",
            },
            StatusCode = 401,
        };

        var result = await adapter.TryWriteProtocolErrorAsync(httpContext, projection);

        result.ShouldBeTrue();
    }

    [Fact]
    public async Task OAuth_Adapter_Should_Map_Authentication_Kind()
    {
        var adapter = new OAuthErrorProtocolAdapter();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/connect/token";

        var projection = new ClientErrorHttpProjection
        {
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.AuthenticationRequired,
                Kind = PublicErrorKind.Authentication,
                Message = "Test",
            },
            StatusCode = 401,
        };

        var result = await adapter.TryWriteProtocolErrorAsync(httpContext, projection);

        result.ShouldBeTrue();
        httpContext.Response.Headers.ContainsKey("WWW-Authenticate").ShouldBeTrue();
    }

    [Fact]
    public async Task OAuth_Adapter_Should_Write_Capped_Retry_After()
    {
        var adapter = new OAuthErrorProtocolAdapter();
        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();
        httpContext.Request.Path = "/connect/token";

        var projection = new ClientErrorHttpProjection
        {
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.RateLimited,
                Kind = PublicErrorKind.RateLimited,
                Message = "slow",
            },
            StatusCode = 429,
            RetryAfterSeconds = 90000,
        };

        var result = await adapter.TryWriteProtocolErrorAsync(httpContext, projection);

        result.ShouldBeTrue();
        httpContext.Response.Headers.RetryAfter.ToString().ShouldBe("86400");
    }

    [Fact]
    public async Task Abp_Adapter_Should_Always_Return_False()
    {
        var adapter = new AbpEnvelopeProtocolAdapter();
        var httpContext = new DefaultHttpContext();

        var result = await adapter.TryWriteProtocolErrorAsync(httpContext, CreateProjection());

        result.ShouldBeFalse();
    }

    [Fact]
    public async Task SignalR_Adapter_Should_Set_Status_Without_Envelope()
    {
        var adapter = new SignalRProtocolAdapter();
        var httpContext = new DefaultHttpContext();

        var result = await adapter.TryWriteProtocolErrorAsync(httpContext, CreateProjection());

        result.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(500);
    }

    private static ClientErrorHttpProjection CreateProjection()
    {
        return new ClientErrorHttpProjection
        {
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.Unexpected,
                Kind = PublicErrorKind.Server,
                Message = "Test error",
            },
            StatusCode = 500,
        };
    }
}