using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.HttpOverrides;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using AbpAdmin.Member.Host;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var development = builder.Environment.IsDevelopment();
var connection = new NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("MemberIdentity")
    ?? throw new InvalidOperationException("Missing ConnectionStrings:MemberIdentity."));
if (connection.Username == null || !Regex.IsMatch(connection.Username, @"\Aabp_member(_[a-z0-9]+)?\z"))
    throw new InvalidOperationException("Use the dedicated database role from provision.sql.");
if (builder.Configuration["Members:DatabasePassword"] is { Length: > 0 } secret)
    connection.Password = secret;
connection.SearchPath = connection.Username;
connection.IncludeErrorDetail = false;
var tenant = builder.Configuration["Members:Tenant"] switch
{
    "Host" => (Guid?)null,
    var value when Guid.TryParse(value, out var id) && id != Guid.Empty => id,
    _ => throw new InvalidOperationException("Members:Tenant must explicitly be Host or a tenant UUID.")
};
var site = new MemberSite(tenant);
builder.Services.AddSingleton(site);
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection.ConnectionString));
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
builder.Services.AddSingleton<PasswordHasher<string>>();
builder.Services.AddSingleton<MemberStore>();
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 8 * 1024);
var protection = builder.Services.AddDataProtection()
    .SetApplicationName($"AbpAdmin.Member.{site.TenantId?.ToString("N") ?? "host"}");
if (builder.Configuration["Members:KeyDirectory"] is { Length: > 0 } directory)
    protection.PersistKeysToFileSystem(new DirectoryInfo(directory));
const string scheme = "Member";
var prefix = development ? "dev-" : "__Host-";
var secure = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
builder.Services.AddAntiforgery(options =>
{
    options.Cookie = new CookieBuilder
    {
        Name = prefix + "MemberAntiForgery", HttpOnly = true, SameSite = SameSiteMode.Strict,
        SecurePolicy = secure, Path = "/", IsEssential = true
    };
    options.HeaderName = "X-Member-CSRF";
});
builder.Services.AddAuthentication(scheme).AddCookie(scheme, options =>
{
    options.Cookie.Name = prefix + "MemberSession";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = secure;
    options.Cookie.Path = "/";
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = async ctx =>
    {
        if (!Guid.TryParse(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var memberId)
            || !Guid.TryParse(ctx.Principal?.FindFirstValue("sid"), out var id) ||
            await ctx.HttpContext.RequestServices.GetRequiredService<MemberStore>()
                .FindSessionAsync(id, memberId, ctx.HttpContext.RequestAborted) is not { } session)
            ctx.RejectPrincipal();
        else
            ctx.HttpContext.Features.Set(session);
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("writes", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (builder.Configuration["Members:TrustedProxy"] is { Length: > 0 } proxy)
{
    var forwarding = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = 1
    };
    forwarding.KnownProxies.Clear();
    forwarding.KnownIPNetworks.Clear();
    forwarding.KnownProxies.Add(IPAddress.Parse(proxy));
    app.UseForwardedHeaders(forwarding);
}
await app.Services.GetRequiredService<MemberStore>().VerifyRoleAsync();
app.UseExceptionHandler(handler => handler.Run(context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    return context.Response.WriteAsJsonAsync(new { message = "服务暂时不可用，请稍后重试。" });
}));
app.Use(async (ctx, next) =>
{
    if (!development && !ctx.Request.IsHttps)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api/member"))
    {
        if (ctx.Request.Headers.ContainsKey("Authorization")) { ctx.Response.StatusCode = 401; return; }
        if (!await ctx.RequestServices.GetRequiredService<MemberStore>().SiteEnabledAsync(ctx.RequestAborted))
        { ctx.Response.StatusCode = 403; return; }
    }
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    if (HttpMethods.IsPost(ctx.Request.Method) &&
        (!ctx.Request.HasJsonContentType() || !await ctx.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(ctx)))
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    await next();
});
app.MapMemberEndpoints();
await app.RunAsync();
