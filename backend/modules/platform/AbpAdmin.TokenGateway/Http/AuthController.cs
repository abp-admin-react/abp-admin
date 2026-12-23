using AbpAdmin.RateLimiting;
using AbpAdmin.TokenGateway.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.Identity;

namespace AbpAdmin.TokenGateway.Http;

public record LoginInput(string? Username, string? UserNameOrEmail, string? Password);

[Route("api/auth")]
public class AuthController(IdentityUserManager users, KeyStore keys, Wallet wallet,
    IOperationRateLimitingChecker rateLimits, IOptions<TokenGatewayOptions> options, ILogger<AuthController> log) : GatewayControllerBase
{
    private static readonly string DummyHash =
        new Microsoft.AspNetCore.Identity.PasswordHasher<Volo.Abp.Identity.IdentityUser>()
            .HashPassword(new Volo.Abp.Identity.IdentityUser(Guid.NewGuid(), "timing-equalizer", "timing-equalizer"), Guid.NewGuid().ToString("N"));

    [HttpPost("login")]
    public Task<IActionResult> Login([FromBody] LoginInput input) => Run(async () =>
    {
        var name = input.Username ?? input.UserNameOrEmail;
        var bad = new GatewayException(GatewayErrorCodes.InvalidCredentials, 401, "账号或密码错误");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(input.Password)) throw bad;

        try
        {
            await rateLimits.CheckAsync(OperationRateLimitingPolicyNames.TokenEndpoint);
            await rateLimits.CheckAsync(OperationRateLimitingPolicyNames.Login, name);
        }
        catch (AbpAdminOperationRateLimitingException ex)
        {
            if (ex.Data.Contains("RetryAfterSeconds") &&
                double.TryParse(ex.Data["RetryAfterSeconds"]?.ToString(), out var retryAfterSeconds))
            {
                Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfterSeconds)).ToString();
            }
            throw GatewayException.RateLimited();
        }

        var user = await users.FindByNameAsync(name) ?? await users.FindByEmailAsync(name);
        if (user is null || !user.IsActive || await users.IsLockedOutAsync(user))
        {
            users.PasswordHasher.VerifyHashedPassword(new Volo.Abp.Identity.IdentityUser(Guid.NewGuid(), "timing-equalizer", "timing-equalizer"), DummyHash, input.Password);
            throw bad;
        }
        if (!await users.CheckPasswordAsync(user, input.Password))
        {
            await users.AccessFailedAsync(user);
            throw bad;
        }
        await users.ResetAccessFailedCountAsync(user);

        var trial = options.Value.TrialTokens;
        if (trial > 0) await wallet.CreditAsync(user.Id, trial, "trial:" + user.Id.ToString("N"));
        var (session, exp) = await keys.IssueSessionAsync(user.Id);
        return Ok(new
        {
            session,
            sessionExpiresAt = exp,
            apiKey = await keys.IssueOrReuseKeyAsync(user.Id),
            user = new { id = user.Id, userName = user.UserName, name = user.Name },
        });
    }, log);
}
