using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Extensions.DependencyInjection;
using OpenIddict.Validation.AspNetCore;
using OpenIddict.Server.AspNetCore;
using AbpAdmin.ClientErrors;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Biz.Template;
using AbpAdmin.Ledger;
using AbpAdmin.Files;
using AbpAdmin.MultiTenancy;
using AbpAdmin.HealthChecks;
using AbpAdmin.AuditLogs;
using AbpAdmin.Elasticsearch;
using Microsoft.OpenApi;
using Volo.Abp;
using Volo.Abp.Studio;
using Volo.Abp.Account.Web;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;
using Volo.Abp.Timing;
using Volo.Abp.UI.Navigation.Urls;
using Volo.Abp.VirtualFileSystem;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.LeptonXLite;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.LeptonXLite.Bundling;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using AbpAdmin.Data;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.Auditing;
using Volo.Abp.Identity;
using Volo.Abp.OpenIddict;
using Volo.Abp.OpenIddict.ExtensionGrantTypes;
using Volo.Abp.OpenIddict.WildcardDomains;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Swashbuckle;
using Volo.Abp.Studio.Client.AspNetCore;
using Volo.Abp.AspNetCore.Mvc.AntiForgery;
using Volo.Abp.AspNetCore.Mvc.Libs;
using Volo.Abp.Security.Claims;
using AbpAdmin.TextTemplates;
using AbpAdmin.Controllers;
using AbpAdmin.Desensitization;
using AbpAdmin.Permissions;
using AbpAdmin.Collection.Chain;
using AbpAdmin.ExtensionGrants;
using AbpAdmin.ExternalLogins;
using AbpAdmin.Gdpr;
using AbpAdmin.Identity;
using AbpAdmin.Logging;
using AbpAdmin.OpenIddict;
using AbpAdmin.OperationLogs;
using AbpAdmin.ScheduledJobs;
using AbpAdmin.SignalR;
using Microsoft.AspNetCore.Mvc;
using Quartz;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.AspNetCore.SignalR;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.BackgroundWorkers.Quartz;
using Volo.Abp.Caching.StackExchangeRedis;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Uow;
using Volo.Abp.Quartz;
using StackExchange.Redis;

namespace AbpAdmin;

[DependsOn(
    typeof(AbpAdminHttpApiModule),
    typeof(AbpStudioClientAspNetCoreModule),
    typeof(AbpAspNetCoreMvcUiLeptonXLiteThemeModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreMultiTenancyModule),
    typeof(AbpAdminApplicationModule),
    typeof(AbpAdminEntityFrameworkCoreModule),
    typeof(AbpAdminBizTemplateModule),
    typeof(AbpAdmin.Webhooks.AbpAdminWebhooksModule),
    typeof(AbpAdmin.Collection.AbpAdminCollectionModule),
    typeof(AbpAdmin.Ordering.AbpAdminOrderingModule),
    typeof(AbpAdmin.TokenGateway.AbpAdminTokenGatewayModule),
    typeof(AbpAdminLedgerModule),
    typeof(AbpCachingStackExchangeRedisModule),
    typeof(AbpAccountWebOpenIddictModule),
    typeof(AbpSwashbuckleModule),
    typeof(AbpAspNetCoreSerilogModule),
    typeof(AbpAspNetCoreSignalRModule),
    typeof(AbpBackgroundWorkersQuartzModule),
    typeof(AbpDistributedLockingModule),
    typeof(AbpAdminElasticsearchModule)
    )]
public class AbpAdminHttpApiHostModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();
        var configuration = context.Services.GetConfiguration();

        PreConfigure<OpenIddictBuilder>(builder =>
        {
            builder.AddValidation(options =>
            {
                options.AddAudiences("AbpAdmin");
                options.UseLocalServer();
                options.UseAspNetCore();
            });
        });

        PreConfigure<OpenIddictServerBuilder>(builder =>
        {
            builder.UseReferenceAccessTokens();
            builder.UseReferenceRefreshTokens();
        });

        PreConfigure<AbpOpenIddictAspNetCoreOptions>(options =>
        {
            options.SelectAccountPage = "/Account/SelectAccount";
        });

        PreConfigure<AbpOpenIddictWildcardDomainOptions>(options =>
            ConfigureLocalTenantCallbacks(options, configuration, hostingEnvironment.IsDevelopment()));

        PreConfigure<OpenIddictServerBuilder>(serverBuilder =>
        {
            serverBuilder.Configure(options =>
            {
                options.GrantTypes.Add(PasswordlessTokenExtensionGrant.ExtensionGrantName);
                options.GrantTypes.Add(ImpersonationTokenExtensionGrant.ExtensionGrantName);
                options.GrantTypes.Add(LinkedAccountExtensionGrant.ExtensionGrantName);
            });

            serverBuilder.AddEventHandler(TenantActivationOpenIddictServerHandler.Descriptor);
            serverBuilder.AddEventHandler(IdentitySessionOpenIddictServerHandler.Descriptor);
            serverBuilder.AddEventHandler(IdentitySessionEndSignOutHandler.Descriptor);
            serverBuilder.AddEventHandler(OpenIddict.RequireS256CodeChallengeHandler.Descriptor);
        });

        var useDevelopmentCertificates = hostingEnvironment.IsDevelopment()
            || configuration.GetValue<bool>("AuthServer:UseDevelopmentCertificates");
        if (!useDevelopmentCertificates)
        {
            PreConfigure<AbpOpenIddictAspNetCoreOptions>(options =>
            {
                options.AddDevelopmentEncryptionAndSigningCertificate = false;
            });

            PreConfigure<OpenIddictServerBuilder>(serverBuilder =>
            {
                serverBuilder.AddProductionEncryptionAndSigningCertificate("openiddict.pfx", configuration["AuthServer:CertificatePassPhrase"]!);
                serverBuilder.SetIssuer(new Uri(configuration["AuthServer:Authority"]!));
            });
        }
        else if (!hostingEnvironment.IsDevelopment())
        {
            PreConfigure<OpenIddictServerBuilder>(serverBuilder =>
            {
                var authority = configuration["AuthServer:Authority"];
                if (!string.IsNullOrWhiteSpace(authority))
                {
                    serverBuilder.SetIssuer(new Uri(authority));
                }
            });
        }

        var usePersistentStore = configuration.GetValue<bool>("Quartz:UsePersistentStore");
        PreConfigure<AbpQuartzOptions>(options =>
        {
            options.Configurator = configure =>
            {
                configure.SchedulerName = configuration["Quartz:SchedulerName"] ?? "AbpAdminScheduler";
                configure.SchedulerId = "AUTO";

                if (!usePersistentStore)
                {
                    return;
                }

                configure.UsePersistentStore(store =>
                {
                    store.UseProperties = true;
                    store.UseSystemTextJsonSerializer();
                    store.UseClustering(cluster =>
                    {
                        cluster.CheckinInterval = TimeSpan.FromSeconds(20);
                        cluster.CheckinMisfireThreshold = TimeSpan.FromSeconds(60);
                    });
                    store.UsePostgres(postgres =>
                    {
                        postgres.ConnectionString = configuration.GetConnectionString("Default")!;
                        postgres.TablePrefix = "QRTZ_";
                    });
                });
            };
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        Configure<AbpClockOptions>(options =>
        {
            options.Kind = DateTimeKind.Utc;
        });

        context.Services.AddOptions<ClientErrorHandlingOptions>()
            .Bind(configuration.GetSection(ClientErrorHandlingOptions.SectionName), binder =>
            {
                binder.ErrorOnUnknownConfiguration = true;
            })
            .ValidateOnStart();

        ChainHttpTransport.AddClient(context.Services, "collection-chain")
            .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(60));
        context.Services.AddSingleton<ChainGatewayFactory>(sp =>
        {
            var options = CollectionChainWorkerOptions.FromConfiguration(configuration);
            return new ChainGatewayFactory(
                sp.GetRequiredService<System.Net.Http.IHttpClientFactory>().CreateClient("collection-chain"),
                sp.GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>(),
                options.EtherscanV2Endpoint ?? AnkrBscChainGateway.DefaultEtherscanV2Endpoint,
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>(),
                sp.GetRequiredService<IServiceScopeFactory>());
        });
        context.Services.AddCollectionChainWorkers(configuration);
        context.Services.AddHostedService<AbpAdmin.Collection.Payments.CollectionPaymentReconciliationWorker>();

        if (hostingEnvironment.IsDevelopment() || configuration.GetValue<bool>("App:EnablePiiLogging"))
        {
            Microsoft.IdentityModel.Logging.IdentityModelEventSource.ShowPII = true;
        }

        if (configuration.GetValue<bool>("App:EnableSecurityArtifactLogging"))
        {
            Microsoft.IdentityModel.Logging.IdentityModelEventSource.ShowPII = true;
            Microsoft.IdentityModel.Logging.IdentityModelEventSource.LogCompleteSecurityArtifact = true;
        }

        if (!configuration.GetValue<bool>("AuthServer:RequireHttpsMetadata"))
        {
            Configure<OpenIddictServerAspNetCoreOptions>(options =>
            {
                options.DisableTransportSecurityRequirement = true;
            });
            
            Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();

                var knownProxies = (configuration["ForwardedHeaders:KnownProxies"] ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Concat(configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .Select(p => p.Trim())
                    .ToArray();
                if (knownProxies.Length == 0)
                {
                    return;
                }

                foreach (var proxy in knownProxies)
                {
                    if (System.Net.IPAddress.TryParse(proxy, out var ip))
                    {
                        options.KnownProxies.Add(ip);
                    }
                    else if (System.Net.IPNetwork.TryParse(proxy.AsSpan(), out var network))
                    {
                        options.KnownIPNetworks.Add(network);
                    }
                    else
                    {
                        throw new InvalidOperationException(
                            $"ForwardedHeaders:KnownProxies 含不可解析项 '{proxy}'（期望单 IP 或 CIDR 网段）。" +
                            "信任边界配置错误拒绝启动：中间件对双空已知代理列表按信任一切 XFF 处理，静默丢项即 fail-open。");
                    }
                }

                options.ForwardedHeaders |= ForwardedHeaders.XForwardedFor;
            });
        }

        if (hostingEnvironment.IsDevelopment())
        {
            Configure<OpenIddictServerAspNetCoreOptions>(options =>
            {
                options.DisableTransportSecurityRequirement = true;
            });
        }

        Configure<AbpOpenIddictExtensionGrantsOptions>(options =>
        {
            options.Grants.Add(PasswordlessTokenExtensionGrant.ExtensionGrantName, new PasswordlessTokenExtensionGrant());
            options.Grants.Add(ImpersonationTokenExtensionGrant.ExtensionGrantName, new ImpersonationTokenExtensionGrant());
            options.Grants.Add(LinkedAccountExtensionGrant.ExtensionGrantName, new LinkedAccountExtensionGrant());
        });

        context.Services.AddTransient<Pages.Account.AbpAdminLoginModel>();
        context.Services.AddTransient<Pages.Account.TwoFactorVerificationModel>();
        context.Services.AddTransient<Pages.Account.LinkLoginModel>();

        ConfigureStudio(hostingEnvironment);
        context.Services.AddScoped<EmployeeSignInManager>();
        context.Services.AddScoped<Volo.Abp.Identity.AspNetCore.AbpSignInManager>(
            sp => sp.GetRequiredService<EmployeeSignInManager>());
        context.Services.AddScoped<SignInManager<Volo.Abp.Identity.IdentityUser>>(
            sp => sp.GetRequiredService<EmployeeSignInManager>());
        ConfigureAuthentication(context);
        ConfigureAntiforgery(configuration);
        ConfigureUrls(configuration);
        ConfigureMultiTenancy();
        ConfigureSecurityHeaders();
        ConfigureBundles(hostingEnvironment);
        ConfigureConventionalControllers();
        ConfigureDefaultDenyAuthorization(context);
        ConfigureHealthChecks(context);
        ConfigureSwagger(context, configuration);
        ConfigureVirtualFileSystem(context);
        ConfigureCors(context, configuration);
        ConfigureRedis(context, configuration);
        context.Services.AddSingleton<EmployeeHubConnections>();
        context.Services.Configure<HubOptions>(options => options.AddFilter<EmployeeHubConnections>());
        context.Services.AddSingleton<EmployeeHubMonitor>();
        context.Services.AddHostedService(sp => sp.GetRequiredService<EmployeeHubMonitor>());
        ConfigureSignalRBackplane(context, configuration);

        Configure<AbpMvcLibsOptions>(options =>
        {
            options.CheckLibs = false;
        });

        Configure<AbpAdminCookieConsentOptions>(configuration.GetSection(AbpAdminCookieConsentOptions.SectionName));
        Configure<AbpApplicationConfigurationOptions>(options =>
        {
            options.Contributors.Add(new CookieConsentApplicationConfigurationContributor());
            options.Contributors.Add(new SignalRApplicationConfigurationContributor());
            options.Contributors.Add(new Identity.EmployeeConfigurationContributor());
            options.Contributors.Add(new DataScopes.DataScopeConfigurationContributor());
        });

        var fileManagementOptions = configuration.GetSection(AbpAdminFileManagementOptions.SectionName)
            .Get<AbpAdminFileManagementOptions>() ?? new AbpAdminFileManagementOptions();
        var maxRequestBodyBytes = GetUploadMaxRequestBodyBytes(fileManagementOptions.MaxByteSizeForEachUpload);
        Configure<FormOptions>(options =>
        {
            options.MultipartBodyLengthLimit = maxRequestBodyBytes;
        });
        context.Services.Configure<KestrelServerOptions>(options =>
        {
            options.Limits.MaxRequestBodySize = maxRequestBodyBytes;
        });

        Configure<AbpAuditingOptions>(options =>
        {
            options.IsEnabled = true;
            options.IsEnabledForGetRequests = configuration.GetValue("Auditing:IsEnabledForGetRequests", false);

            options.IgnoredTypes.Add(typeof(Dictionary<string, string>));

            options.EntityHistorySelectors.AddAllEntities();

            options.Contributors.Add(new SensitiveEntityChangeScrubbingContributor());
        });

        Configure<LogRetentionOptions>(options =>
        {
            options.OperationLogRetentionDays = configuration.GetValue("OperationLogs:RetentionDays", 0);
            options.AuditLogRetentionDays = configuration.GetValue("Auditing:RetentionDays", 0);
            options.BatchSize = configuration.GetValue("LogRetention:BatchSize", 1000);
        });

        ConfigureDesensitization(context);
        ConfigureOperationLogging(context);
    }

    private void ConfigureDesensitization(ServiceConfigurationContext context)
    {
        var phone = new MaskedAttribute(MaskKindEnum.Mobile) { PlaintextPermission = AbpAdminPermissions.Identity.Users.ViewContact };
        var email = new MaskedAttribute(MaskKindEnum.Email) { PlaintextPermission = AbpAdminPermissions.Identity.Users.ViewContact };
        var registry = new MaskingRuleRegistry()
            .Add<IdentityUserDto>(u => u.PhoneNumber, phone)
            .Add<IdentityUserDto>(u => u.Email, email)
            .Add<Volo.Abp.Users.UserData>(u => u.PhoneNumber, phone)
            .Add<Volo.Abp.Users.UserData>(u => u.Email, email);
        context.Services.AddSingleton(registry);
        context.Services.AddOptions<JsonOptions>().Configure<MaskingPermissionGate>((options, gate) =>
            MaskingJsonSetup.Configure(options.JsonSerializerOptions, registry, gate));
    }

    private void ConfigureOperationLogging(ServiceConfigurationContext context)
    {
        context.Services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<OperationLogActionFilter>();
        });
    }

    private void ConfigureRedis(ServiceConfigurationContext context, IConfiguration configuration)
    {
        var connection = AbpAdmin.Modules.DeploymentLockingConfiguration.Configure(context.Services, configuration);
        if (connection == null) return;

        context.Services.AddHealthChecks().AddCheck<SharedRedisHealthCheck>(
            "Redis", tags: ["redis"], timeout: TimeSpan.FromSeconds(2));

        var dataProtection = context.Services
            .AddDataProtection()
            .SetApplicationName("AbpAdmin")
            .PersistKeysToStackExchangeRedis(
                connection.GetDatabase,
                BuildDataProtectionKeyName(
                    context.Services.GetHostingEnvironment().EnvironmentName,
                    GetInstanceDiscriminator(configuration)));

        var certificatePath = configuration["DataProtection:CertificatePath"];
        if (!string.IsNullOrWhiteSpace(certificatePath))
        {
            var certificatePassword = configuration["DataProtection:CertificatePassword"];
            dataProtection.ProtectKeysWithCertificate(
                System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(
                    certificatePath,
                    string.IsNullOrEmpty(certificatePassword) ? null : certificatePassword));
        }
    }

    internal static string? GetInstanceDiscriminator(IConfiguration configuration)
    {
        var discriminator = configuration["App:InstanceDiscriminator"]?.Trim();
        return string.IsNullOrEmpty(discriminator) ? null : discriminator;
    }

    internal static string BuildDataProtectionKeyName(string environmentName, string? instanceDiscriminator)
    {
        instanceDiscriminator = instanceDiscriminator?.Trim();
        return string.IsNullOrEmpty(instanceDiscriminator)
            ? $"AbpAdmin:DataProtection-Keys:{environmentName}"
            : $"AbpAdmin:DataProtection-Keys:{environmentName}:{instanceDiscriminator}";
    }

    private void ConfigureSignalRBackplane(ServiceConfigurationContext context, IConfiguration configuration)
    {
        var redisConfiguration = configuration["Redis:Configuration"];
        if (redisConfiguration.IsNullOrWhiteSpace() ||
            !configuration.GetValue<bool>("SignalR:UseRedisBackplane"))
        {
            return;
        }

        var environmentName = context.Services.GetHostingEnvironment().EnvironmentName;
        var instanceDiscriminator = GetInstanceDiscriminator(configuration);

        context.Services
            .AddSignalR()
            .AddStackExchangeRedis(redisConfiguration!, options =>
            {
                options.Configuration.ChannelPrefix = RedisChannel.Literal(
                    string.IsNullOrEmpty(instanceDiscriminator)
                        ? $"AbpAdmin:SignalR:{environmentName}"
                        : $"AbpAdmin:SignalR:{environmentName}:{instanceDiscriminator}");
            });
    }

    private const string SignalRHubPathPrefix = "/signalr-hubs";

    private static void UseSignalRQueryStringAuthentication(IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(
                    SignalRHubPathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var accessToken = context.Request.Query["access_token"].FirstOrDefault();

                if (!accessToken.IsNullOrWhiteSpace())
                {
                    if (!context.Request.Headers.ContainsKey(HeaderNames.Authorization))
                    {
                        context.Request.Headers.Authorization = $"Bearer {accessToken}";
                    }

                    RemoveAccessToken(context.Request);
                }
            }
            else if (context.Request.Query.ContainsKey("access_token"))
            {
                RemoveAccessToken(context.Request);
            }

            await next(context);
        });

        static void RemoveAccessToken(HttpRequest request)
        {
            var query = QueryHelpers.ParseQuery(request.QueryString.Value);
            query.Remove("access_token");
            request.QueryString = QueryString.Create(
                query.SelectMany(kv => kv.Value.Select(v => new KeyValuePair<string, string?>(kv.Key, v))));
        }
    }

    private void ConfigureStudio(IHostEnvironment hostingEnvironment)
    {
        if (hostingEnvironment.IsProduction())
        {
            Configure<AbpStudioClientOptions>(options =>
            {
                options.IsLinkEnabled = false;
            });
        }
    }

    private void ConfigureAuthentication(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        context.Services.ForwardIdentityAuthenticationForBearer(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;
        });

        // 外部约束：OpenIddict 默认也从表单和查询串取令牌。修改风险：只清理 URL 会让普通 API 仍接受表单令牌。
        context.Services.Configure<OpenIddictValidationAspNetCoreOptions>(options =>
        {
            options.DisableAccessTokenExtractionFromQueryString = true;
            options.DisableAccessTokenExtractionFromBodyForm = true;
        });

        context.Services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
            options.Cookie.SecurePolicy = configuration.GetValue("AuthServer:RequireHttpsMetadata", true)
                ? CookieSecurePolicy.Always
                : CookieSecurePolicy.SameAsRequest;

            options.Events.OnRedirectToLogin = ctx =>
                RedirectOrWriteErrorAsync(ctx, StatusCodes.Status401Unauthorized, ClientErrorCodes.AuthenticationRequired);
            options.Events.OnRedirectToAccessDenied = ctx =>
                RedirectOrWriteErrorAsync(ctx, StatusCodes.Status403Forbidden, ClientErrorCodes.Forbidden);
        });

        context.Services.AddAuthentication()
            .AddGitHub(options =>
            {
                options.ClientId = "placeholder";
                options.ClientSecret = "placeholder";
                options.CallbackPath = "/signin-github";
            })
            .AddMicrosoftAccount(options =>
            {
                options.ClientId = "placeholder";
                options.ClientSecret = "placeholder";
                options.CallbackPath = "/signin-microsoft";
            })
            .AddWeixin(options =>
            {
                options.ClientId = "placeholder";
                options.ClientSecret = "placeholder";
                options.CallbackPath = "/signin-weixin";
            })
            .AddGoogle(options =>
            {
                options.ClientId = "placeholder";
                options.ClientSecret = "placeholder";
                options.CallbackPath = "/signin-google";
            });

        context.Services.AddAbpDynamicOptions<AspNet.Security.OAuth.GitHub.GitHubAuthenticationOptions, DynamicExternalLoginOptionsManager<AspNet.Security.OAuth.GitHub.GitHubAuthenticationOptions>>();
        context.Services.AddAbpDynamicOptions<Microsoft.AspNetCore.Authentication.MicrosoftAccount.MicrosoftAccountOptions, DynamicExternalLoginOptionsManager<Microsoft.AspNetCore.Authentication.MicrosoftAccount.MicrosoftAccountOptions>>();
        context.Services.AddAbpDynamicOptions<AspNet.Security.OAuth.Weixin.WeixinAuthenticationOptions, DynamicExternalLoginOptionsManager<AspNet.Security.OAuth.Weixin.WeixinAuthenticationOptions>>();
        context.Services.AddAbpDynamicOptions<Microsoft.AspNetCore.Authentication.Google.GoogleOptions, DynamicExternalLoginOptionsManager<Microsoft.AspNetCore.Authentication.Google.GoogleOptions>>();

        var authority = context.Services.GetConfiguration()["AuthServer:Authority"] ?? "https://localhost:44300";
        if (Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri))
        {
            Configure<IdentityPasskeyOptions>(options =>
            {
                options.ServerDomain = authorityUri.Host;
            });
        }

        context.Services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options =>
        {
            var signingIn = options.Events.OnSigningIn;
            options.Events.OnSigningIn = async cookie =>
            {
                await signingIn(cookie);
                await EmployeeTicket.StampCookieAsync(cookie);
            };
            var validatePrincipal = options.Events.OnValidatePrincipal;
            options.Events.OnValidatePrincipal = async cookieContext =>
            {
                if (cookieContext.Principal?.FindFirst(AbpClaimTypes.TenantId) != null
                    && Tenants.HostLoginTenantResolveContributor.IsHostLogin(cookieContext.Request))
                {
                    cookieContext.RejectPrincipal();
                    return;
                }

                await EmployeeTicket.ValidateCookieAsync(cookieContext, validatePrincipal);
            };

            var previous = options.Events.OnRedirectToLogin;
            options.Events.OnRedirectToLogin = async redirectContext =>
            {
                var currentTenant = redirectContext.HttpContext.RequestServices.GetRequiredService<ICurrentTenant>();
                if (currentTenant.Id.HasValue)
                {
                    redirectContext.RedirectUri = QueryHelpers.AddQueryString(
                        redirectContext.RedirectUri,
                        "__tenant",
                        currentTenant.Id.Value.ToString());
                }

                if (previous != null)
                {
                    await previous(redirectContext);
                    return;
                }

                redirectContext.Response.Redirect(redirectContext.RedirectUri);
            };
        });
    }

    private static async Task RedirectOrWriteErrorAsync(
        RedirectContext<CookieAuthenticationOptions> context, int statusCode, string errorCode)
    {
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Redirect(context.RedirectUri);
            return;
        }

        context.Response.StatusCode = statusCode;
        var dispatcher = context.HttpContext.RequestServices.GetService<AbpAdmin.HttpApi.ClientErrors.ClientErrorHttpDispatcher>();
        if (dispatcher != null)
        {
            await dispatcher.WriteKnownAsync(context.HttpContext, errorCode, statusCode);
        }
    }

    private void ConfigureAntiforgery(IConfiguration configuration)
    {
        Configure<AbpAntiForgeryOptions>(options =>
        {
            options.AutoValidate = true;
            // 外部约束：浏览器会丢弃未带 Secure 的 SameSite=None Cookie。修改风险：HTTP 环境沿用 ABP 默认值会导致防伪校验失败。
            var https = (configuration["App:SelfUrl"] ?? string.Empty).StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            options.TokenCookie.SameSite = https ? Microsoft.AspNetCore.Http.SameSiteMode.None : Microsoft.AspNetCore.Http.SameSiteMode.Lax;
            options.TokenCookie.SecurePolicy = https ? Microsoft.AspNetCore.Http.CookieSecurePolicy.Always : Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest;
        });
    }

    internal static void ConfigureLocalTenantCallbacks(
        AbpOpenIddictWildcardDomainOptions options, IConfiguration configuration, bool isDevelopment)
    {
        if (!isDevelopment && !configuration.GetValue<bool>("App:EnableWildcardDomainSupport"))
        {
            return;
        }

        var origins = new HashSet<string>(StringComparer.Ordinal);
        AddLoopbackOrigin(configuration["OpenIddict:Applications:AbpAdmin_App:RootUrl"]);
        if (isDevelopment && configuration["App:SpaUrl"] is { } template &&
            template.Contains("://{0}.localhost", StringComparison.OrdinalIgnoreCase))
        {
            AddLoopbackOrigin(template.Replace("://{0}.", "://", StringComparison.Ordinal));
        }

        foreach (var origin in origins)
        {
            options.EnableWildcardDomainSupport = true;
            options.WildcardDomainsFormat.Add(origin);
            options.WildcardDomainsFormat.Add(origin + "/user/callback");
            options.WildcardDomainsFormat.Add(origin + "/user/login");
        }

        void AddLoopbackOrigin(string? value)
        {
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                (uri.Host == "localhost" || uri.Host == "127.0.0.1" || uri.Host == "[::1]") &&
                uri.UserInfo.Length == 0 && uri.PathAndQuery == "/" && uri.Fragment.Length == 0)
            {
                var port = uri.IsDefaultPort ? "" : $":{uri.Port}";
                origins.Add($"{uri.Scheme}://{{0}}.localhost{port}");
            }
        }
    }

    private void ConfigureUrls(IConfiguration configuration)
    {
        Configure<AppUrlOptions>(options =>
        {
            options.Applications["MVC"].RootUrl = configuration["App:SelfUrl"];
            options.Applications["SPA"].RootUrl = configuration["App:SpaUrl"] ?? configuration["OpenIddict:Applications:AbpAdmin_App:RootUrl"];
            options.RedirectAllowedUrls.AddRange(configuration["App:RedirectAllowedUrls"]?.Split(',') ?? Array.Empty<string>());
        });
    }

    private void ConfigureMultiTenancy()
    {
        Configure<AbpTenantResolveOptions>(options =>
        {
            var currentUser = options.TenantResolvers.FirstOrDefault(x => x.Name == "CurrentUser");
            var query = options.TenantResolvers.FirstOrDefault(x => x.Name == "QueryString");
            var header = options.TenantResolvers.FirstOrDefault(x => x.Name == "Header");
            if (currentUser != null && query != null)
            {
                options.TenantResolvers.Remove(query);
                options.TenantResolvers.Insert(options.TenantResolvers.IndexOf(currentUser), query);
            }
            if (currentUser != null && header != null)
            {
                options.TenantResolvers.Remove(header);
                options.TenantResolvers.Insert(options.TenantResolvers.IndexOf(currentUser), header);
            }

            options.AddDomainTenantResolver("{0}.localhost");
            options.TenantResolvers.Insert(0, new Tenants.HostLoginTenantResolveContributor());
        });
    }

    private void ConfigureSecurityHeaders()
    {
        Configure<Volo.Abp.AspNetCore.Security.AbpSecurityHeadersOptions>(options =>
        {
            options.UseContentSecurityPolicyHeader = true;
            options.ContentSecurityPolicyValue = "object-src 'none'; form-action 'self'; frame-ancestors 'none'";
        });
    }

    private void ConfigureBundles(IHostEnvironment hostingEnvironment)
    {
        Configure<AbpBundlingOptions>(options =>
        {
            options.StyleBundles.Configure(
                LeptonXLiteThemeBundles.Styles.Global,
                bundle =>
                {
                    bundle.AddFiles("/global-styles.css");
                }
            );

            options.ScriptBundles.Configure(
                LeptonXLiteThemeBundles.Scripts.Global,
                bundle =>
                {
                    bundle.AddFiles("/global-scripts.js");
                    if (hostingEnvironment.IsDevelopment())
                    {
                        bundle.AddFiles("/dev-login-helper.js");
                    }
                }
            );
        });
    }

    private void ConfigureVirtualFileSystem(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        if (hostingEnvironment.IsDevelopment())
        {
            Configure<AbpVirtualFileSystemOptions>(options =>
            {
                options.FileSets.ReplaceEmbeddedByPhysical<AbpAdminDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}AbpAdmin.Domain.Shared"));
                options.FileSets.ReplaceEmbeddedByPhysical<AbpAdminDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}AbpAdmin.Domain"));
                options.FileSets.ReplaceEmbeddedByPhysical<AbpAdminApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}AbpAdmin.Application.Contracts"));
                options.FileSets.ReplaceEmbeddedByPhysical<AbpAdminApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}AbpAdmin.Application"));
            });
        }
    }

    private void ConfigureConventionalControllers()
    {
        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.FormBodyBindingIgnoredTypes.Add(
                typeof(AbpAdmin.Profile.UploadAvatarInput));

            options.ConventionalControllers.Create(
                typeof(AbpAdminApplicationModule).Assembly,
                settings =>
                {
                    settings.UrlActionNameNormalizer = context =>
                        context.ControllerName == "OpenIddictScope" &&
                        context.Action.ActionName == "GetAll"
                            ? "all"
                            : context.ActionNameInUrl;
                });
        });
    }

    private static void ConfigureSwagger(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddAbpSwaggerGenWithOidc(
            configuration["AuthServer:Authority"]!,
            ["AbpAdmin"],
            [AbpSwaggerOidcFlows.AuthorizationCode],
            null,
            options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "AbpAdmin API", Version = "v1" });
                options.SupportNonNullableReferenceTypes();
                options.DocInclusionPredicate((docName, description) => true);
                options.CustomSchemaIds(type => type.FullName);

                foreach (var xmlFile in Directory.GetFiles(AppContext.BaseDirectory, "AbpAdmin*.xml"))
                {
                    options.IncludeXmlComments(xmlFile);
                }
            });
    }

    private void ConfigureCors(ServiceConfigurationContext context, IConfiguration configuration)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();
        context.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(builder =>
            {
                builder
                    .SetIsOriginAllowed(origin => IsAllowedSpaOrigin(origin, configuration, hostingEnvironment))
                    .WithAbpExposedHeaders()
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });
    }

    private static bool IsAllowedSpaOrigin(string origin, IConfiguration configuration, IHostEnvironment hostingEnvironment)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var isConfiguredOrigin = ConfiguredCorsOrigins(configuration).Contains(origin.TrimEnd('/'), StringComparer.OrdinalIgnoreCase);
        if (isConfiguredOrigin)
        {
            return true;
        }

        return hostingEnvironment.IsDevelopment() &&
               (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase));
    }

    private static string[] ConfiguredCorsOrigins(IConfiguration configuration)
    {
        return configuration["App:CorsOrigins"]?
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(o => o.Trim().RemovePostFix("/"))
            .ToArray() ?? Array.Empty<string>();
    }

    private void ConfigureHealthChecks(ServiceConfigurationContext context)
    {
        context.Services.AddAbpAdminHealthChecks();
    }

    private void ConfigureDefaultDenyAuthorization(ServiceConfigurationContext context)
    {
        context.Services.Configure<Microsoft.AspNetCore.Authorization.AuthorizationOptions>(options =>
        {
            options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
        });

        context.Services.Configure<MvcOptions>(options =>
        {
            options.Conventions.Add(new Authorization.OpenIddictConnectEndpointsConvention());
            options.Conventions.Add(new Authorization.PreLoginApiEndpointsConvention());
        });

        context.Services.Configure<Microsoft.AspNetCore.Mvc.RazorPages.RazorPagesOptions>(options =>
        {
            options.Conventions.Add(new Authorization.PreLoginRazorPagesConvention());
        });
    }

    internal static long GetUploadMaxRequestBodyBytes(long maxUploadBytes) =>
        maxUploadBytes + 1024L * 1024;

    public override async Task OnPreApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        await PostgresStartupPreflight.EnsureConnectableAsync(
            context.ServiceProvider.GetRequiredService<IConfiguration>(),
            context.ServiceProvider.GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>());

        WarnOnIncoherentRedisPosture(context);

        await MigrateSchemaIfConfiguredAsync(context);
    }

    private static void WarnOnIncoherentRedisPosture(ApplicationInitializationContext context)
    {
        var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = context.ServiceProvider
            .GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>();

        if (ShouldWarnOnIncoherentRedisPosture(configuration))
        {
            logger.LogWarning(
                "SignalR:UseRedisBackplane is true but Redis:IsEnabled is false: the backplane broadcasts " +
                "cross-instance via Redis while distributed locks and DataProtection signing keys stay " +
                "instance-local. In a multi-instance deployment cookies/OpenIddict tokens signed on one " +
                "instance fail validation on another. Set Redis:IsEnabled=true for the multi-instance " +
                "posture (see appsettings.Production.json).");
        }

        var hostingEnvironment = context.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
        if (ShouldWarnOnTemplateRedisConfiguration(configuration, hostingEnvironment.EnvironmentName))
        {
            logger.LogWarning(
                "Redis:IsEnabled is true but Redis:Configuration is still the shipped template default " +
                "(127.0.0.1:6379). Unless Redis genuinely runs on this host, override it via the " +
                "Redis__Configuration environment variable (or appsettings.secrets.json) — locks and " +
                "DataProtection signing keys will otherwise silently target the wrong instance.");
        }
    }

    internal static bool ShouldWarnOnIncoherentRedisPosture(IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("SignalR:UseRedisBackplane"))
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(configuration["Redis:Configuration"]))
        {
            return false;
        }
        return bool.TryParse(configuration["Redis:IsEnabled"], out var redisEnabled) && !redisEnabled;
    }

    internal const string ShippedTemplateRedisConfiguration = "127.0.0.1:6379,defaultDatabase=0,abortConnect=false";

    internal static bool ShouldWarnOnTemplateRedisConfiguration(
        IConfiguration configuration, string environmentName)
    {
        if (environmentName == "Development")
        {
            return false;
        }
        if (bool.TryParse(configuration["Redis:IsEnabled"], out var redisEnabled) && !redisEnabled)
        {
            return false;
        }
        return configuration["Redis:Configuration"] is string cfg
               && (cfg == ShippedTemplateRedisConfiguration || cfg == "127.0.0.1:6379");
    }

    internal async Task MigrateSchemaIfConfiguredAsync(ApplicationInitializationContext context)
    {
        var autoMigrate = context.ServiceProvider.GetRequiredService<IConfiguration>()
            .GetValue<bool>("Database:AutoMigrateOnStartup");
        if (!autoMigrate)
        {
            using var validationScope = context.ServiceProvider.CreateScope();
            var modules = await validationScope.ServiceProvider
                .GetRequiredService<Modules.IDeploymentModuleStateReader>().GetAsync();
            if (!modules.Initialized)
                throw new AbpInitializationException("Deployment modules have not been initialized. Run AbpAdmin.DbMigrator with this deployment's database and Redis configuration before starting the Host (Modules:InitializationMode=New for a new installation; Upgrade for an existing installation).");
            return;
        }

        using (var scope = context.ServiceProvider.CreateScope())
        {
            bool needsMigration;
            try
            {
                var schemaMigrators = scope.ServiceProvider
                    .GetServices<IAbpAdminDbSchemaMigrator>();
                needsMigration = false;
                foreach (var schemaMigrator in schemaMigrators)
                {
                    if (await schemaMigrator.HasPendingAsync())
                    {
                        needsMigration = true;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                context.ServiceProvider.GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>()
                    .LogWarning(ex, "迁移待办检查失败（库不可读或 History 表缺失），视为需要迁移，走完整迁移流程");
                needsMigration = true;
            }

            if (needsMigration)
            {
                await scope.ServiceProvider
                    .GetRequiredService<AbpAdminDbMigrationService>()
                    .MigrateAsync();
            }
            else
            {
                context.ServiceProvider.GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>()
                    .LogInformation("数据库 schema 已就绪（EF 迁移均已应用、History 记账齐全），跳过自动迁移");
                await ApplyRuntimeDataUpdatesAsync(scope.ServiceProvider);
            }
        }
    }

    private static async Task ApplyRuntimeDataUpdatesAsync(IServiceProvider serviceProvider)
    {
        await serviceProvider.GetRequiredService<Modules.DeploymentModuleManager>().InitializeAsync();
        await serviceProvider.GetRequiredService<Identity.AbpAdminPermissionDataSeedContributor>()
            .UpgradeExistingAdministratorsAsync();
        using var uow = serviceProvider.GetRequiredService<Volo.Abp.Uow.IUnitOfWorkManager>()
            .Begin(requiresNew: true, isTransactional: true);
        await serviceProvider.GetRequiredService<Menus.MenuManager>().SeedHostTemplateAsync();
        await uow.CompleteAsync();
    }

    public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();
        var env = context.GetEnvironment();

        app.UseForwardedHeaders();

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseCorrelationId();

        app.UseAbpRequestLocalization();

        if (!env.IsDevelopment())
        {
            app.UseErrorPage();
            app.Use(async (httpContext, next) =>
            {
                var path = httpContext.Request.Path;
                if ((path.StartsWithSegments("/api") || path.StartsWithSegments("/signalr-hubs")
                    || path.StartsWithSegments("/Account/Register"))
                    && httpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodePagesFeature>() is { } statusPages)
                {
                    statusPages.Enabled = false;
                }
                await next();
            });
        }

        app.UseFriendlyBusinessException();

        app.UseFileUploadContentGuard();

        app.UseRouting();

        app.MapAbpStaticAssets().AllowAnonymous();

        app.UseAbpStudioLink();
        app.UseAbpSecurityHeaders();
        app.UseCors();

        UseSignalRQueryStringAuthentication(app);

        app.UseMiddleware<AbpAdmin.OpenIddict.TokenEndpointRateLimitingMiddleware>();

        app.UseAuthentication();
        app.UseAbpOpenIddictValidation();

        if (MultiTenancyConsts.IsEnabled)
        {
            app.UseMultiTenancy();

            app.Use(async (httpContext, next) =>
            {
                var path = httpContext.Request.Path;
                var isMachineSurface = path.StartsWithSegments("/api") || path.StartsWithSegments("/signalr-hubs");
                if (isMachineSurface
                    && httpContext.User.Identity?.IsAuthenticated == true)
                {
                    var currentUser = httpContext.RequestServices.GetRequiredService<Volo.Abp.Users.ICurrentUser>();
                    var currentTenant = httpContext.RequestServices.GetRequiredService<ICurrentTenant>();
                    var claimTenant = currentUser.TenantId;
                    if ((currentUser.Id.HasValue || claimTenant.HasValue) && currentTenant.Id != claimTenant)
                    {
                        httpContext.RequestServices
                            .GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>()
                            .LogWarning("Tenant mismatch blocked. ClaimTenant={ClaimTenant} ResolvedTenant={ResolvedTenant} Path={Path}",
                                claimTenant, currentTenant.Id, httpContext.Request.Path);
                        var dispatcher = httpContext.RequestServices
                            .GetRequiredService<AbpAdmin.HttpApi.ClientErrors.ClientErrorHttpDispatcher>();
                        await dispatcher.WriteKnownAsync(
                            httpContext,
                            ClientErrorCodes.Forbidden,
                            StatusCodes.Status403Forbidden);
                        return;
                    }
                }

                await next();
            });
        }

        app.UseUnitOfWork();
        app.UseMiddleware<IdentitySessionValidationMiddleware>();
        app.UseDynamicClaims();
        app.UseMiddleware<AbpAdmin.DataScopes.DataScopeMiddleware>();

        var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();
        if (env.IsDevelopment() || configuration.GetValue<bool>("App:EnableSwaggerInProduction"))
        {
            app.UseSwagger();
            app.UseAbpSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", "AbpAdmin API");

                options.OAuthClientId(configuration["AuthServer:SwaggerClientId"]);
            });
        }

        app.UseAuthorization();

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseConfiguredEndpoints();

        await context.AddBackgroundWorkerAsync<IdentitySessionCleanupBackgroundWorker>();
        await context.AddBackgroundWorkerAsync<LogRetentionBackgroundWorker>();
        await context.AddBackgroundWorkerAsync<AbpAdmin.TokenGateway.Core.ReservationJanitor>();

        using (var scope = context.ServiceProvider.CreateScope())
        {
            var worker = scope.ServiceProvider.GetRequiredService<StaticTemplateSaveWorker>();
            await worker.SaveStaticTemplatesToDatabaseAsync();
        }

        var hubLifetimeManagerType = context.ServiceProvider
            .GetRequiredService<HubLifetimeManager<NotificationHub>>().GetType();
        context.ServiceProvider
            .GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>()
            .LogInformation(
                "SignalR HubLifetimeManager<NotificationHub> = {HubLifetimeManagerType} (SignalR:UseRedisBackplane={UseRedisBackplane})",
                hubLifetimeManagerType.Name,
                configuration.GetValue<bool>("SignalR:UseRedisBackplane"));

        var boundFileManagementOptions = context.ServiceProvider
            .GetRequiredService<IOptions<AbpAdminFileManagementOptions>>().Value;
        context.ServiceProvider
            .GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>()
            .LogInformation(
                "上传体积限制：请求体上限 {MaxRequestBodyMiB} MiB = FileManagement:MaxByteSizeForEachUpload({MaxUploadMiB} MiB) + 1 MiB multipart 编码余量；单文件上限 {MaxFileMiB} MiB（FileManagement:MaxByteSizeForEachFile）；入口 nginx 闸门（web/nginx.conf client_max_body_size）须 ≥ 请求体上限",
                GetUploadMaxRequestBodyBytes(boundFileManagementOptions.MaxByteSizeForEachUpload) / 1024.0 / 1024.0,
                boundFileManagementOptions.MaxByteSizeForEachUpload / 1024.0 / 1024.0,
                boundFileManagementOptions.MaxByteSizeForEachFile / 1024.0 / 1024.0);
    }

    public override async Task OnPostApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        var distributedLock = context.ServiceProvider.GetRequiredService<IAbpDistributedLock>();
        var logger = context.ServiceProvider.GetRequiredService<ILogger<AbpAdminHttpApiHostModule>>();

        var lockType = distributedLock.GetType().FullName;
        await using (var probe = await distributedLock.TryAcquireAsync(
                         "startup-probe", TimeSpan.Zero))
        {
            logger.LogInformation(
                "IAbpDistributedLock implementation: {Type}, probe acquired: {Acquired}",
                lockType, probe != null);
        }

        var scheduler = context.ServiceProvider.GetRequiredService<IScheduledJobScheduler>();
        await scheduler.ScheduleAllAsync();
    }
}

