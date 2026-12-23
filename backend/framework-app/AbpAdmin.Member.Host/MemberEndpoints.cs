using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;

namespace AbpAdmin.Member.Host;

internal static class MemberEndpoints
{
    internal sealed record RegisterInput(string? Email, string? Nickname, string? Password);
    internal sealed record LoginInput(string? Email, string? Password);
    internal sealed record PasswordInput(string? Password, string? NewPassword);
    internal sealed record ConfirmInput(string? Password);

    private static bool ValidEmail(string? email) => email is { Length: <= 254 and > 2 }
        && !email.Any(char.IsWhiteSpace) && !email.Any(char.IsControl) && new EmailAddressAttribute().IsValid(email);
    private static bool ValidPassword(string? password) => password is { Length: >= 12 and <= 128 }
        && !string.IsNullOrWhiteSpace(password);

    internal static void MapMemberEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/member");
        group.MapGet("/session", (HttpContext ctx, IAntiforgery csrf) => Results.Ok(new
        {
            csrfToken = csrf.GetAndStoreTokens(ctx).RequestToken,
            member = ctx.Features.Get<MemberSession>()?.Profile
        }));

        group.MapPost("/register", Register).RequireRateLimiting("writes");
        group.MapPost("/login", Login).RequireRateLimiting("writes");
        group.MapPost("/logout", Logout).RequireAuthorization();
        group.MapPost("/password", ChangePassword).RequireAuthorization().RequireRateLimiting("writes");
        group.MapPost("/link-code", IssueCode).RequireAuthorization().RequireRateLimiting("writes");
    }

    private static async Task<IResult> Register(RegisterInput input, MemberStore store, HttpContext ctx, CancellationToken token)
    {
        if (ctx.User.Identity?.IsAuthenticated == true) return Results.Conflict();
        var email = input.Email?.Trim();
        var nickname = input.Nickname?.Trim();
        if (!ValidEmail(email) || nickname is not { Length: >= 1 and <= 64 } || nickname.Any(char.IsControl)
            || !ValidPassword(input.Password))
            return Results.BadRequest(new { message = "请检查邮箱、昵称和密码长度。" });

        return await store.RegisterAsync(email!, nickname, input.Password!, token) == null
            ? Results.Conflict(new { message = "无法使用此邮箱注册，请检查邮箱或直接登录。" })
            : Results.StatusCode(StatusCodes.Status201Created);
    }

    private static async Task<IResult> Login(LoginInput input, MemberStore store, HttpContext ctx, CancellationToken token)
    {
        if (ctx.User.Identity?.IsAuthenticated == true) return Results.Conflict();
        var email = input.Email?.Trim();
        if (!ValidEmail(email) || input.Password is not { Length: >= 1 and <= 128 } ||
            await store.LoginAsync(email!, input.Password, token) is not { } ticket)
            return Results.Unauthorized();
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, ticket.Member.ToString()),
            new Claim("sid", ticket.Session.ToString())
        }, "Member");
        await ctx.SignInAsync("Member", new ClaimsPrincipal(identity),
            new AuthenticationProperties { ExpiresUtc = ticket.Expires, AllowRefresh = false });
        return Results.NoContent();
    }

    private static async Task<IResult> Logout(HttpContext ctx, MemberStore store, CancellationToken token)
    {
        await store.LogoutAsync(ctx.Features.Get<MemberSession>()!, token);
        await ctx.SignOutAsync("Member");
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePassword(PasswordInput input, HttpContext ctx, MemberStore store, CancellationToken token)
    {
        if (input.Password is not { Length: >= 1 and <= 128 } || !ValidPassword(input.NewPassword)
            || input.NewPassword == input.Password)
            return Results.BadRequest(new { message = "新密码请使用 12 到 128 个字符，且不要与当前密码相同。" });
        if (!await store.ConfirmAsync(ctx.Features.Get<MemberSession>()!, input.Password, input.NewPassword, null, token))
            return Results.BadRequest(new { message = "无法更改密码，请检查当前会员密码。" });
        await ctx.SignOutAsync("Member");
        return Results.NoContent();
    }

    private static async Task<IResult> IssueCode(ConfirmInput input, HttpContext ctx, MemberStore store, CancellationToken token)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
        if (input.Password is not { Length: >= 1 and <= 128 } ||
            !await store.ConfirmAsync(ctx.Features.Get<MemberSession>()!, input.Password, null, digest, token))
            return Results.BadRequest(new { message = "无法生成关联码，请检查会员密码。" });
        return Results.Ok(new { code, expiresInSeconds = (int)MemberStore.CodeLifetime.TotalSeconds });
    }
}
