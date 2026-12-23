using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using AbpAdmin.Account;
using AbpAdmin.HttpStubs;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.OpenIddict;

public abstract class ConnectTokenExchangeTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly RecordingConnectTokenHandler _handler;
    private readonly OpenIddictTokenExchanger _openIddictExchanger;
    private readonly ImpersonationTokenExchanger _impersonationExchanger;
    private readonly PasswordlessTokenExchanger _passwordlessExchanger;
    private readonly LinkedAccountTokenExchanger _linkedExchanger;

    protected ConnectTokenExchangeTests()
    {
        _handler = GetRequiredService<RecordingConnectTokenHandler>();
        _openIddictExchanger = GetRequiredService<OpenIddictTokenExchanger>();
        _impersonationExchanger = GetRequiredService<ImpersonationTokenExchanger>();
        _passwordlessExchanger = GetRequiredService<PasswordlessTokenExchanger>();
        _linkedExchanger = GetRequiredService<LinkedAccountTokenExchanger>();
        _handler.Reset();
    }

    [Fact]
    public async Task Client_credentials_success_posts_form_and_maps_token()
    {
        _handler.Enqueue(HttpStatusCode.OK,
            """{"access_token":"at-1","token_type":"Bearer","expires_in":3600,"scope":"a b"}""");

        var result = await _openIddictExchanger.ExchangeAsync("cid", "csecret", new[] { "a", "b" });

        result.AccessToken.ShouldBe("at-1");
        result.TokenType.ShouldBe("Bearer");
        result.ExpiresInSeconds.ShouldBe(3600);
        result.GrantedScopes.ShouldBe(new[] { "a", "b" });

        var request = _handler.RecordedRequests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.RequestUri.ToString().ShouldBe("https://authserver-test.invalid/connect/token");
        request.Form["grant_type"].ShouldBe("client_credentials");
        request.Form["client_id"].ShouldBe("cid");
        request.Form["client_secret"].ShouldBe("csecret");
        request.Form["scope"].ShouldBe("a b");
        request.Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task Oauth_error_body_maps_to_business_exception_reason()
    {
        _handler.Enqueue(HttpStatusCode.Unauthorized,
            """{"error":"invalid_client","error_description":"Invalid client secret"}""");

        var exception = await Should.ThrowAsync<BusinessException>(
            () => _openIddictExchanger.ExchangeAsync("cid", "wrong", new[] { "a" }));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.OpenIddict.GenerateAccessTokenFailed);
        exception.Data["reason"]?.ToString().ShouldBe("invalid_client: Invalid client secret");
    }

    [Fact]
    public async Task Non_json_error_body_falls_back_to_http_status()
    {
        _handler.Enqueue(HttpStatusCode.BadGateway, "<html>Bad Gateway</html>", "text/html");

        var exception = await Should.ThrowAsync<BusinessException>(
            () => _openIddictExchanger.ExchangeAsync("cid", "csecret", new[] { "a" }));

        exception.Data["reason"]?.ToString().ShouldBe("HTTP 502");
    }

    [Fact]
    public async Task Success_without_access_token_throws_explicit_business_error()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"token_type":"Bearer","expires_in":3600}""");

        var exception = await Should.ThrowAsync<BusinessException>(
            () => _openIddictExchanger.ExchangeAsync("cid", "csecret", new[] { "a" }));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.OpenIddict.GenerateAccessTokenFailed);
        exception.Data["reason"]?.ToString().ShouldBe("token 端点响应缺少 access_token");
    }

    [Fact]
    public async Task Success_with_non_json_body_throws_explicit_business_error()
    {
        _handler.Enqueue(HttpStatusCode.OK, "<html>sign-in page</html>", "text/html");

        var exception = await Should.ThrowAsync<BusinessException>(
            () => _impersonationExchanger.ExchangeAsync("access-1", new Dictionary<string, string>()));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.ImpersonationTokenExchangeFailed);
        exception.Data["reason"]?.ToString().ShouldBe("token 端点响应缺少 access_token");
    }

    [Fact]
    public async Task Network_failure_propagates_without_suppression()
    {
        _handler.EnqueueException(() => new HttpRequestException("connection refused"));

        await Should.ThrowAsync<HttpRequestException>(
            () => _openIddictExchanger.ExchangeAsync("cid", "csecret", new[] { "a" }));

        _handler.RecordedRequests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Impersonation_success_sends_bearer_and_merges_extra_parameters()
    {
        _handler.Enqueue(HttpStatusCode.OK,
            """{"access_token":"imp-1","expires_in":120,"refresh_token":"rt-1"}""");

        var result = await _impersonationExchanger.ExchangeAsync(
            "access-1",
            new Dictionary<string, string> { ["user_id"] = "u-1" },
            "cid-2");

        result.AccessToken.ShouldBe("imp-1");
        result.ExpiresIn.ShouldBe(120);
        result.RefreshToken.ShouldBe("rt-1");
        result.TokenType.ShouldBe("Bearer");

        var request = _handler.RecordedRequests.ShouldHaveSingleItem();
        request.Authorization.ShouldBe("Bearer access-1");
        request.Form["grant_type"].ShouldBe(AbpAdminOpenIddictDefaults.GrantTypes.Impersonation);
        request.Form["client_id"].ShouldBe("cid-2");
        request.Form["user_id"].ShouldBe("u-1");
    }

    [Fact]
    public async Task Impersonation_oauth_error_maps_to_business_exception_reason()
    {
        _handler.Enqueue(HttpStatusCode.BadRequest,
            """{"error":"invalid_grant","error_description":"target user not found"}""");

        var exception = await Should.ThrowAsync<BusinessException>(
            () => _impersonationExchanger.ExchangeAsync("access-1", new Dictionary<string, string>()));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.ImpersonationTokenExchangeFailed);
        exception.Data["reason"]?.ToString().ShouldBe("invalid_grant: target user not found");
    }

    [Fact]
    public async Task Passwordless_exchange_posts_email_and_token_without_authorization()
    {
        _handler.Enqueue(HttpStatusCode.OK,
            """{"access_token":"pl-1","token_type":"Bearer","expires_in":90,"refresh_token":"rt-1"}""");

        var result = await _passwordlessExchanger.ExchangeAsync("u@x.test", code: null, magicLinkToken: "tok-1", tenantId: null);

        result.AccessToken.ShouldBe("pl-1");
        result.RefreshToken.ShouldBe("rt-1");
        result.ExpiresIn.ShouldBe(90);
        result.TokenType.ShouldBe("Bearer");

        var request = _handler.RecordedRequests.ShouldHaveSingleItem();
        request.Form["grant_type"].ShouldBe(AbpAdminOpenIddictDefaults.GrantTypes.Passwordless);
        request.Form["email"].ShouldBe("u@x.test");
        request.Form["magic_link_token"].ShouldBe("tok-1");
        request.Authorization.ShouldBeNull();
        request.Headers.TryGetValue("__tenant", out var tenantHeader).ShouldBeTrue();
        (tenantHeader ?? string.Empty).ShouldBe(string.Empty, "host 换票不带租户值");
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Too many attempts, please retry later"}""")]
    [InlineData(HttpStatusCode.OK, """{"access_token":" ","refresh_token":"rt-1"}""")]
    public async Task Passwordless_exchange_error_is_masked_as_InvalidMagicLink_without_leaking_reason(
        HttpStatusCode status, string response)
    {
        _handler.Enqueue(status, response);

        var exception = await Should.ThrowAsync<BusinessException>(
            () => _passwordlessExchanger.ExchangeAsync("u@x.test", code: "123456", magicLinkToken: null, tenantId: null));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.InvalidMagicLink);
        exception.Data.Contains("reason").ShouldBeFalse();
    }

    [Fact]
    public async Task Linked_exchange_preserves_the_token_type_when_optional_fields_are_absent()
    {
        _handler.Enqueue(HttpStatusCode.OK, """{"access_token":"lk-1","token_type":"DPoP"}""");

        var result = await _linkedExchanger.ExchangeAsync(Guid.NewGuid(), "access-1");

        result.TokenType.ShouldBe("DPoP");
        result.ExpiresIn.ShouldBe(0);
        result.RefreshToken.ShouldBeNull();
    }

    [Fact]
    public async Task Linked_exchange_sends_bearer_target_user_and_tenant_header()
    {
        _handler.Enqueue(HttpStatusCode.OK,
            """{"access_token":"lk-1","expires_in":3600,"refresh_token":"rt-1"}""");

        var tenantId = Guid.NewGuid();
        var result = await _linkedExchanger.ExchangeAsync(
            Guid.NewGuid(), "access-1", "cid-3", tenantId);

        result.AccessToken.ShouldBe("lk-1");

        var request = _handler.RecordedRequests.ShouldHaveSingleItem();
        request.Form["grant_type"].ShouldBe(AbpAdminOpenIddictDefaults.GrantTypes.LinkedAccount);
        request.Form["target_user_id"].ShouldNotBeNullOrWhiteSpace();
        request.Form["client_id"].ShouldBe("cid-3");
        request.Authorization.ShouldBe("Bearer access-1");
        request.Headers["__tenant"].ShouldBe(tenantId.ToString());
    }
}
