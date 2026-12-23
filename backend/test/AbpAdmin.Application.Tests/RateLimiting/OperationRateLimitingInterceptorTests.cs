using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.RateLimiting;

public abstract class OperationRateLimitingInterceptorTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly RateLimitingTestAppService _service;
    private readonly ClassLevelRateLimitingTestAppService _classLevelService;

    private AbpAdminOperationRateLimitingOptions RateLimitingOptions =>
        GetRequiredService<Microsoft.Extensions.Options.IOptions<AbpAdminOperationRateLimitingOptions>>().Value;

    protected OperationRateLimitingInterceptorTests()
    {
        _service = GetRequiredService<RateLimitingTestAppService>();
        _classLevelService = GetRequiredService<ClassLevelRateLimitingTestAppService>();
    }

    private void ResetPlaceholderPolicy(int maxCount)
    {
        RateLimitingOptions.AddPolicy(InterceptorTestPolicies.Placeholder, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), maxCount)));
    }

    private void ResetOverridePolicy(int maxCount)
    {
        RateLimitingOptions.AddPolicy(InterceptorTestPolicies.PlaceholderOverride, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), maxCount)));
    }

    [Fact]
    public async Task Attribute_Should_Work_On_Virtual_Method()
    {
        ResetPlaceholderPolicy(2);
        var key = Guid.NewGuid().ToString("N");

        await _service.VirtualLimitedMethodAsync(key);
        await _service.VirtualLimitedMethodAsync(key);

        var ex = await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _service.VirtualLimitedMethodAsync(key));
        ex.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.OperationRateLimitExceeded);

        await _service.VirtualLimitedMethodAsync(Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public async Task Attribute_Should_Not_Work_On_NonVirtual_Method()
    {
        ResetPlaceholderPolicy(1);
        var key = Guid.NewGuid().ToString("N");

        await _service.NonVirtualLimitedMethodAsync(key);
        await _service.NonVirtualLimitedMethodAsync(key);
        await _service.NonVirtualLimitedMethodAsync(key);
    }

    [Fact]
    public async Task Multiple_RateLimitingParameter_Should_Throw()
    {
        ResetPlaceholderPolicy(100);

        var ex = await Should.ThrowAsync<AbpException>(
            _service.MultiMarkedParameterMethodAsync("a", "b"));
        ex.Message.ShouldContain("RateLimitingParameter");
    }

    [Fact]
    public async Task Interface_Parameter_Should_Be_Resolved()
    {
        ResetPlaceholderPolicy(1);
        var key = Guid.NewGuid().ToString("N");

        await _service.InterfaceParameterMethodAsync(new TestPartitionInput { Value = key });
        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _service.InterfaceParameterMethodAsync(new TestPartitionInput { Value = key }));

        await _service.InterfaceParameterMethodAsync(new TestPartitionInput { Value = Guid.NewGuid().ToString("N") });
    }

    [Fact]
    public async Task Unresolvable_Parameter_Should_Share_Null_Partition()
    {
        RateLimitingOptions.AddPolicy(InterceptorTestPolicies.NullPartition, p => p
            .AddRule(r => r.PartitionByParameter()
                .WithFixedWindow(TimeSpan.FromMinutes(10), 1)));

        var service = GetRequiredService<NullPartitionTestAppService>();

        await service.UnresolvableParameterMethodAsync(12345);
        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            service.UnresolvableParameterMethodAsync(67890));
    }

    [Fact]
    public async Task Class_Level_Attribute_Should_Apply_To_All_Virtual_Methods()
    {
        ResetPlaceholderPolicy(1);
        var key = Guid.NewGuid().ToString("N");

        await _classLevelService.MethodOneAsync(key);
        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _classLevelService.MethodOneAsync(key));

        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _classLevelService.MethodTwoAsync(key));
    }

    [Fact]
    public async Task Method_Level_Attribute_Should_Override_Class_Level()
    {
        ResetPlaceholderPolicy(1);
        ResetOverridePolicy(100);
        var key = Guid.NewGuid().ToString("N");

        await _classLevelService.MethodThreeAsync(key);
        await _classLevelService.MethodThreeAsync(key);
        await _classLevelService.MethodThreeAsync(key);

        await _classLevelService.MethodOneAsync(key);
        await Should.ThrowAsync<AbpAdminOperationRateLimitingException>(
            _classLevelService.MethodOneAsync(key));
    }
}

public static class InterceptorTestPolicies
{
    public const string Placeholder = "InterceptorTest_Placeholder";
    public const string PlaceholderOverride = "InterceptorTest_PlaceholderOverride";
    public const string NullPartition = "InterceptorTest_NullPartition";
}

public class RateLimitingTestAppService : ApplicationService
{
    [OperationRateLimiting(InterceptorTestPolicies.Placeholder)]
    public virtual Task VirtualLimitedMethodAsync([RateLimitingParameter] string userKey)
    {
        return Task.CompletedTask;
    }

    [OperationRateLimiting(InterceptorTestPolicies.Placeholder)]
    public Task NonVirtualLimitedMethodAsync([RateLimitingParameter] string userKey)
    {
        return Task.CompletedTask;
    }

    [OperationRateLimiting(InterceptorTestPolicies.Placeholder)]
    public virtual Task MultiMarkedParameterMethodAsync(
        [RateLimitingParameter] string first,
        [RateLimitingParameter] string second)
    {
        return Task.CompletedTask;
    }

    [OperationRateLimiting(InterceptorTestPolicies.Placeholder)]
    public virtual Task InterfaceParameterMethodAsync(TestPartitionInput input)
    {
        return Task.CompletedTask;
    }
}

public class NullPartitionTestAppService : ApplicationService
{
    [OperationRateLimiting(InterceptorTestPolicies.NullPartition)]
    public virtual Task UnresolvableParameterMethodAsync(int number)
    {
        return Task.CompletedTask;
    }
}

[OperationRateLimiting(InterceptorTestPolicies.Placeholder)]
public class ClassLevelRateLimitingTestAppService : ApplicationService
{
    public virtual Task MethodOneAsync([RateLimitingParameter] string userKey)
    {
        return Task.CompletedTask;
    }

    public virtual Task MethodTwoAsync([RateLimitingParameter] string userKey)
    {
        return Task.CompletedTask;
    }

    [OperationRateLimiting(InterceptorTestPolicies.PlaceholderOverride)]
    public virtual Task MethodThreeAsync([RateLimitingParameter] string userKey)
    {
        return Task.CompletedTask;
    }
}

public class TestPartitionInput : IHasOperationRateLimitingParameter
{
    public string? Value { get; set; }

    public string? GetPartitionParameter() => Value;
}
