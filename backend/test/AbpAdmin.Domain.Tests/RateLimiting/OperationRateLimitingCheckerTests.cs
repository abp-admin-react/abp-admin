using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Xunit;

namespace AbpAdmin.RateLimiting;

public abstract class OperationRateLimitingCheckerTests<TStartupModule> : AbpAdminDomainTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IOperationRateLimitingChecker _checker;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;
    private readonly ICurrentTenant _currentTenant;

    private AbpAdminOperationRateLimitingOptions RateLimitingOptions =>
        GetRequiredService<IOptions<AbpAdminOperationRateLimitingOptions>>().Value;

    protected OperationRateLimitingCheckerTests()
    {
        _checker = GetRequiredService<IOperationRateLimitingChecker>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private string AddTestPolicy(Action<OperationRateLimitingPolicyBuilder> build)
    {
        var name = $"Test_{Guid.NewGuid():N}";
        RateLimitingOptions.AddPolicy(name, build);
        return name;
    }

    private IDisposable ChangeCurrentUser(Guid userId, string userName, string? email = null, string? phone = null)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, userId.ToString()),
            new Claim(AbpClaimTypes.UserName, userName),
            new Claim(AbpClaimTypes.Email, email ?? $"{userName}@test.com"),
        });
        if (phone != null)
        {
            identity.AddClaim(new Claim(AbpClaimTypes.PhoneNumber, phone));
        }
        return _currentPrincipalAccessor.Change(new ClaimsPrincipal(identity));
    }

    [Fact]
    public async Task CheckAsync_Should_Increment_Count_And_Throw_When_Exceeded()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 3)));

        await _checker.CheckAsync(policy, "user-a");
        await _checker.CheckAsync(policy, "user-a");
        await _checker.CheckAsync(policy, "user-a");

        var ex = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, "user-a"));
        ex.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.OperationRateLimitExceeded);

        await _checker.CheckAsync(policy, "user-b");
    }

    [Fact]
    public async Task IsAllowedAsync_Should_Be_ReadOnly()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 2)));

        for (var i = 0; i < 100; i++)
        {
            (await _checker.IsAllowedAsync(policy, "ro-user")).ShouldBeTrue();
        }

        await _checker.CheckAsync(policy, "ro-user");
        await _checker.CheckAsync(policy, "ro-user");

        (await _checker.IsAllowedAsync(policy, "ro-user")).ShouldBeFalse();
    }

    [Fact]
    public async Task GetStatusAsync_Should_Be_ReadOnly_And_Report_Counts()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 5)));

        for (var i = 0; i < 100; i++)
        {
            var s = await _checker.GetStatusAsync(policy, "status-user");
            s.IsAllowed.ShouldBeTrue();
            s.RemainingCount.ShouldBe(5);
            s.MaxCount.ShouldBe(5);
        }

        await _checker.CheckAsync(policy, "status-user");
        await _checker.CheckAsync(policy, "status-user");

        var status = await _checker.GetStatusAsync(policy, "status-user");
        status.IsAllowed.ShouldBeTrue();
        status.RemainingCount.ShouldBe(3);
        status.MaxCount.ShouldBe(5);
    }

    [Fact]
    public async Task ResetAsync_Should_Clear_Count()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 2)));

        await _checker.CheckAsync(policy, "reset-user");
        await _checker.CheckAsync(policy, "reset-user");
        (await _checker.IsAllowedAsync(policy, "reset-user")).ShouldBeFalse();

        await _checker.ResetAsync(policy, "reset-user");
        (await _checker.IsAllowedAsync(policy, "reset-user")).ShouldBeTrue();
        await _checker.CheckAsync(policy, "reset-user");
    }

    [Fact]
    public async Task Disabled_Should_Allow_Everything()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        RateLimitingOptions.IsEnabled = false;
        try
        {
            await _checker.CheckAsync(policy, "disabled-user");
            await _checker.CheckAsync(policy, "disabled-user");
            await _checker.CheckAsync(policy, "disabled-user");

            (await _checker.IsAllowedAsync(policy, "disabled-user")).ShouldBeTrue();

            var status = await _checker.GetStatusAsync(policy, "disabled-user");
            status.IsAllowed.ShouldBeTrue();
            status.RemainingCount.ShouldBe(int.MaxValue);
        }
        finally
        {
            RateLimitingOptions.IsEnabled = true;
        }
    }

    [Fact]
    public async Task PartitionByParameter_Should_Use_Raw_Value()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        await _checker.CheckAsync(policy, "Raw Value 123");
        await _checker.CheckAsync(policy, "raw value 123");

        var ex = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, "Raw Value 123"));
        ex.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.OperationRateLimitExceeded);
    }

    [Fact]
    public async Task PartitionByCurrentUser_Should_Isolate_Per_User()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByCurrentUser()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        var otherUserId = Guid.NewGuid();

        await _checker.CheckAsync(policy);
        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy));

        using (ChangeCurrentUser(otherUserId, "cu-other"))
        {
            await _checker.CheckAsync(policy);
        }
    }

    [Fact]
    public async Task PartitionByCurrentUser_Anonymous_When_Not_Logged_In()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 100)));

        var resolver = GetRequiredService<PartitionKeyResolvers.CurrentUserOperationRateLimitingPartitionKeyResolver>();
        using (_currentPrincipalAccessor.Change(new ClaimsPrincipal(new ClaimsIdentity())))
        {
            var key = await resolver.ResolveAsync(new OperationRateLimitingContext());
            key.ShouldBe("anonymous");
        }
    }

    [Fact]
    public async Task PartitionByCurrentTenant_Should_Return_Host_For_Host()
    {
        var resolver = GetRequiredService<PartitionKeyResolvers.CurrentTenantOperationRateLimitingPartitionKeyResolver>();

        _currentTenant.Id.ShouldBeNull();
        var key = await resolver.ResolveAsync(new OperationRateLimitingContext());
        key.ShouldBe("host");
    }

    [Fact]
    public async Task PartitionByClientIp_Should_Use_Provider_Value()
    {
        var resolver = GetRequiredService<PartitionKeyResolvers.ClientIpOperationRateLimitingPartitionKeyResolver>();

        FakeOperationRateLimitingClientIpProvider.CurrentIp = "192.168.1.100";
        try
        {
            var key = await resolver.ResolveAsync(new OperationRateLimitingContext());
            key.ShouldBe("192.168.1.100");
        }
        finally
        {
            FakeOperationRateLimitingClientIpProvider.CurrentIp = "10.0.0.1";
        }
    }

    [Fact]
    public async Task ClientIp_Partition_Derives_Solely_From_Provider_Not_From_Xff_Header()
    {
        var resolver = GetRequiredService<PartitionKeyResolvers.ClientIpOperationRateLimitingPartitionKeyResolver>();
        FakeOperationRateLimitingClientIpProvider.CurrentIp = "::ffff:10.99.0.30";
        try
        {
            var key1 = await resolver.ResolveAsync(new OperationRateLimitingContext());
            var key2 = await resolver.ResolveAsync(new OperationRateLimitingContext());
            key1.ShouldBe("::ffff:10.99.0.30");
            key2.ShouldBe(key1, "XFF 不参与分区：同对端 IP 的请求共享一个桶（坍缩语义，修复走 KnownProxies 显式钉代理）");
        }
        finally
        {
            FakeOperationRateLimitingClientIpProvider.CurrentIp = "10.0.0.1";
        }
    }

    [Fact]
    public async Task PartitionByEmail_Should_Normalize_Upper_And_Fallback_To_CurrentUser()
    {
        var resolver = GetRequiredService<PartitionKeyResolvers.EmailOperationRateLimitingPartitionKeyResolver>();

        var key1 = await resolver.ResolveAsync(new OperationRateLimitingContext { Parameter = "MixedCase@Test.com" });
        key1.ShouldBe("MIXEDCASE@TEST.COM");

        var key2 = await resolver.ResolveAsync(new OperationRateLimitingContext());
        key2.ShouldBe("ADMIN@ABP.IO");
    }

    [Fact]
    public async Task PartitionByPhoneNumber_Should_Strip_Formatting_And_Fallback_To_CurrentUser()
    {
        var resolver = GetRequiredService<PartitionKeyResolvers.PhoneNumberOperationRateLimitingPartitionKeyResolver>();

        var key1 = await resolver.ResolveAsync(new OperationRateLimitingContext { Parameter = "+86 (138) 0013-8000.5" });
        key1.ShouldBe("+86138001380005");

        using (ChangeCurrentUser(Guid.NewGuid(), "phone-user", phone: "+1 (555) 123-4567"))
        {
            var key2 = await resolver.ResolveAsync(new OperationRateLimitingContext());
            key2.ShouldBe("+15551234567");
        }
    }

    [Fact]
    public async Task PartitionBy_Custom_Resolver_Should_Work()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionBy("TestCustom")
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        RateLimitingOptions.AddPartitionKeyResolver("TestCustom", typeof(TestCustomPartitionKeyResolver));

        await _checker.CheckAsync(policy, "ignored");
        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, "also-ignored"));
    }

    [Fact]
    public async Task PartitionBy_Unregistered_Resolver_Should_Throw()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionBy("NotRegistered")
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        var ex = await Should.ThrowAsync<AbpException>(
            _checker.CheckAsync(policy, "x"));
        ex.Message.ShouldContain("NotRegistered");
    }

    [Fact]
    public async Task MultiRule_And_Semantics()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 6)
                .WithName("ByParam"))
            .AddRule(r => r.PartitionByCurrentUser()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 5)
                .WithName("ByUser")));

        for (var i = 0; i < 6; i++)
        {
            using (ChangeCurrentUser(Guid.NewGuid(), $"mr-user-{i}"))
            {
                await _checker.CheckAsync(policy, "same-ip");
            }
        }

        using (ChangeCurrentUser(Guid.NewGuid(), "mr-user-7"))
        {
            await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
                _checker.CheckAsync(policy, "same-ip"));
        }

        var fixedUserId = Guid.NewGuid();
        using (ChangeCurrentUser(fixedUserId, "mr-fixed"))
        {
            for (var i = 0; i < 5; i++)
            {
                await _checker.CheckAsync(policy, $"ip-{i}");
            }
            await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
                _checker.CheckAsync(policy, "ip-new"));
        }
    }

    [Fact]
    public async Task MultiRule_Denied_Rule_Should_Not_Increment_Other_Rules()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 3)
                .WithName("IpRule"))
            .AddRule(r => r.PartitionByCurrentUser()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)
                .WithName("UserRule")));

        var userId = Guid.NewGuid();
        using (ChangeCurrentUser(userId, "nr-user"))
        {
            await _checker.CheckAsync(policy, "ip-x");

            var status = await _checker.GetStatusAsync(policy, "ip-x");
            status.IsAllowed.ShouldBeFalse();
            status.MaxCount.ShouldBe(1);

            await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
                _checker.CheckAsync(policy, "ip-x"));
            await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
                _checker.CheckAsync(policy, "ip-x"));
        }

        using (ChangeCurrentUser(Guid.NewGuid(), "nr-user-2"))
        {
            await _checker.CheckAsync(policy, "ip-x");
        }

        using (ChangeCurrentUser(Guid.NewGuid(), "nr-user-3"))
        {
            await _checker.CheckAsync(policy, "ip-x");

            var denied = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
                _checker.CheckAsync(policy, "ip-x"));
            denied.Data["MaxCount"].ShouldBe(3);
        }
    }

    [Fact]
    public async Task Named_Rule_Should_Keep_Count_When_Parameters_Change()
    {
        var policyName = $"Test_Named_{Guid.NewGuid():N}";

        RateLimitingOptions.AddPolicy(policyName, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 100)
                .WithName("StableRule")));

        await _checker.CheckAsync(policyName, "named-user");
        await _checker.CheckAsync(policyName, "named-user");

        RateLimitingOptions.AddPolicy(policyName, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 3)
                .WithName("StableRule")));

        var status = await _checker.GetStatusAsync(policyName, "named-user");
        status.RemainingCount.ShouldBe(1);
    }

    [Fact]
    public async Task Unnamed_Rule_Should_Reset_Count_When_Parameters_Change()
    {
        var policyName = $"Test_Unnamed_{Guid.NewGuid():N}";

        RateLimitingOptions.AddPolicy(policyName, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 100)));

        await _checker.CheckAsync(policyName, "unnamed-user");
        await _checker.CheckAsync(policyName, "unnamed-user");

        RateLimitingOptions.AddPolicy(policyName, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 3)));

        var status = await _checker.GetStatusAsync(policyName, "unnamed-user");
        status.RemainingCount.ShouldBe(3);
    }

    [Fact]
    public async Task Ban_Rule_Should_Always_Deny_With_Null_RetryAfter()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 0)));

        var ex = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, "banned-user"));

        ex.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.OperationBanned);
        ex.Data["RetryAfter"].ShouldBeNull();
        ex.Data["RetryAfterSeconds"].ShouldBeNull();

        (await _checker.IsAllowedAsync(policy, "banned-user")).ShouldBeFalse();

        var status = await _checker.GetStatusAsync(policy, "banned-user");
        status.IsAllowed.ShouldBeFalse();
        status.RetryAfter.ShouldBeNull();
    }

    [Fact]
    public async Task Exception_Data_Should_Contain_All_10_Keys()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(15), 1)));

        await _checker.CheckAsync(policy, "data-user");

        var ex = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, "data-user"));

        ex.Data["PolicyName"].ShouldBe(policy);
        ex.Data["MaxCount"].ShouldBe(1);
        ex.Data["CurrentCount"].ShouldBe(1);
        ex.Data["RemainingCount"].ShouldBe(0);
        ex.Data["RetryAfterSeconds"].ShouldNotBeNull();
        ((double)ex.Data["RetryAfterSeconds"]!).ShouldBeGreaterThan(0);
        ex.Data["RetryAfterMinutes"].ShouldNotBeNull();
        ex.Data["RetryAfter"].ShouldNotBeNull();
        ex.Data["WindowDurationSeconds"].ShouldBe(900.0);
        ex.Data["WindowDescription"].ShouldNotBeNull();
        ex.Data["RuleDetails"].ShouldNotBeNull();
    }

    [Fact]
    public async Task Exception_Data_Should_Include_ExtraProperties()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        var context = new OperationRateLimitingContext
        {
            Parameter = "ep-user",
            ExtraProperties = { ["CustomKey"] = "CustomValue" }
        };

        await _checker.CheckAsync(policy, context);

        var ex = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, context));
        ex.Data["CustomKey"].ShouldBe("CustomValue");
    }

    [Fact]
    public async Task MultiTenancy_Rule_Should_Isolate_Per_Tenant()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)
                .WithMultiTenancy()));

        await _checker.CheckAsync(policy, "mt-user");
        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, "mt-user"));

        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId, "test-tenant"))
        {
            await _checker.CheckAsync(policy, "mt-user");
            await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
                _checker.CheckAsync(policy, "mt-user"));
        }
    }

    [Fact]
    public async Task Non_MultiTenancy_Rule_Should_Share_Count_Across_Tenants()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        await _checker.CheckAsync(policy, "shared-user");

        using (_currentTenant.Change(Guid.NewGuid(), "shared-tenant"))
        {
            await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
                _checker.CheckAsync(policy, "shared-user"));
        }
    }

    [Fact]
    public async Task CacheKey_Format_Should_Match_Convention()
    {
        var policyName = $"Test_Key_{Guid.NewGuid():N}";
        RateLimitingOptions.AddPolicy(policyName, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)
                .WithName("KeyRule")));

        await _checker.CheckAsync(policyName, "key-user");
        var cache = GetRequiredService<Volo.Abp.Caching.IDistributedCache<OperationRateLimitingCounterCacheItem>>();
        var counter = await cache.GetAsync($"orl:{policyName}:KeyRule:key-user");
        counter.ShouldNotBeNull();
        counter.Count.ShouldBe(1);

        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policyName, "key-user"));

        await _checker.CheckAsync(policyName, "key-user-2");
    }

    [Fact]
    public async Task Unregistered_Policy_Should_Throw()
    {
        var ex = await Should.ThrowAsync<AbpException>(
            _checker.CheckAsync("NoSuchPolicy_" + Guid.NewGuid().ToString("N"), "x"));
        ex.Message.ShouldContain("未注册");
    }

    [Fact]
    public async Task Expired_Window_Residual_Cache_Item_Should_Reset_On_Next_Operation()
    {
        var cache = GetRequiredService<Volo.Abp.Caching.IDistributedCache<OperationRateLimitingCounterCacheItem>>();
        var cacheKey = $"orl:Test_ExpiredWindow:{Guid.NewGuid():N}:expired-user";
        var window = TimeSpan.FromMinutes(10);

        await cache.SetAsync(
            cacheKey,
            new OperationRateLimitingCounterCacheItem(100, DateTimeOffset.UtcNow.AddSeconds(-1)),
            new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = window
            });

        var store = GetRequiredService<IOperationRateLimitingStore>();
        var counter = await store.IncrementAsync(cacheKey, window, window);
        counter.Count.ShouldBe(1);
        counter.ExpiresAt.ShouldNotBeNull();
        counter.ExpiresAt.Value.ShouldBeGreaterThan(DateTimeOffset.UtcNow);

        var getOrAddResult = await store.GetOrAddAsync(cacheKey, window, window);
        getOrAddResult.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Expired_Window_Should_Allow_After_Window_Ends()
    {
        var policy = AddTestPolicy(p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        await _checker.CheckAsync(policy, "window-user");
        var ex = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _checker.CheckAsync(policy, "window-user"));
        ((double)ex.Data["RetryAfterSeconds"]!).ShouldBeGreaterThan(0);

        var cacheKey = $"orl:{policy}:600:1:Parameter:window-user";
        await GetRequiredService<Volo.Abp.Caching.IDistributedCache<OperationRateLimitingCounterCacheItem>>()
            .SetAsync(
                cacheKey,
                new OperationRateLimitingCounterCacheItem(1, DateTimeOffset.UtcNow.AddSeconds(-1)),
                new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
                });

        await _checker.CheckAsync(policy, "window-user");
    }
}

public abstract class SmsPolicyIpRuleTests<TStartupModule> : AbpAdminDomainTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private AbpAdminOperationRateLimitingOptions Options =>
        GetRequiredService<Microsoft.Extensions.Options.IOptions<AbpAdminOperationRateLimitingOptions>>().Value;

    [Theory]
    [InlineData(OperationRateLimitingPolicyNames.SmsVerificationCode, "SmsVerificationCodeByIp")]
    [InlineData(OperationRateLimitingPolicyNames.SmsNotification, "SmsNotificationByIp")]
    public void SmsSendSide_Policies_Must_Carry_ClientIp_Rule(string policyName, string expectedRuleName)
    {
        var policy = Options.Policies[policyName];

        var ipRule = policy.Rules.FirstOrDefault(r => r.Name == expectedRuleName);
        ipRule.ShouldNotBeNull($"SMS 发送侧策略 {policyName} 必须带 {expectedRuleName} IP 并联规则");
        ipRule!.PartitionType.ShouldBe(OperationRateLimitingPartitionType.ClientIp);
    }
}

public class TestCustomPartitionKeyResolver : IOperationRateLimitingPartitionKeyResolver, Volo.Abp.DependencyInjection.ITransientDependency
{
    public Task<string?> ResolveAsync(OperationRateLimitingContext context)
        => Task.FromResult<string?>("custom-fixed");
}
