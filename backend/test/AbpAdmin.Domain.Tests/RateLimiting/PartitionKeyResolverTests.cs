using System.Threading.Tasks;
using AbpAdmin.RateLimiting.PartitionKeyResolvers;
using Shouldly;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.RateLimiting;

public abstract class PartitionKeyResolverTests<TStartupModule> : AbpAdminDomainTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    [Fact]
    public async Task Parameter_Resolver_Truncates_Overlong_Input_To_256()
    {
        var resolver = GetRequiredService<ParameterOperationRateLimitingPartitionKeyResolver>();

        var key = await resolver.ResolveAsync(new OperationRateLimitingContext
        {
            Parameter = new string('A', 10000),
        });

        key.ShouldNotBeNull();
        key.Length.ShouldBe(OperationRateLimitingPartitionKeys.MaxLength);
    }

    [Fact]
    public async Task Parameter_Resolver_Truncates_Exactly_One_Over_Boundary()
    {
        var resolver = GetRequiredService<ParameterOperationRateLimitingPartitionKeyResolver>();

        var key = await resolver.ResolveAsync(new OperationRateLimitingContext
        {
            Parameter = new string('B', OperationRateLimitingPartitionKeys.MaxLength + 1),
        });

        key.ShouldNotBeNull();
        key.Length.ShouldBe(OperationRateLimitingPartitionKeys.MaxLength);
        key.ShouldBe(new string('B', OperationRateLimitingPartitionKeys.MaxLength));
    }

    [Fact]
    public async Task Parameter_Resolver_Keeps_Bounded_Input_Intact()
    {
        var resolver = GetRequiredService<ParameterOperationRateLimitingPartitionKeyResolver>();
        var exact = new string('B', OperationRateLimitingPartitionKeys.MaxLength);

        (await resolver.ResolveAsync(new OperationRateLimitingContext { Parameter = exact })).ShouldBe(exact);
        (await resolver.ResolveAsync(new OperationRateLimitingContext { Parameter = "short" })).ShouldBe("short");
        (await resolver.ResolveAsync(new OperationRateLimitingContext { Parameter = null })).ShouldBeNull();
    }

    [Fact]
    public async Task Email_Resolver_Uppercases_Then_Truncates()
    {
        var resolver = GetRequiredService<EmailOperationRateLimitingPartitionKeyResolver>();

        var key = await resolver.ResolveAsync(new OperationRateLimitingContext
        {
            Parameter = new string('a', 300),
        });

        key.ShouldNotBeNull();
        key.Length.ShouldBe(OperationRateLimitingPartitionKeys.MaxLength);
        key.ShouldContain('A');
        key.ShouldNotContain('a');
    }

    [Fact]
    public async Task PhoneNumber_Resolver_Normalizes_Then_Truncates()
    {
        var resolver = GetRequiredService<PhoneNumberOperationRateLimitingPartitionKeyResolver>();

        var normalized = await resolver.ResolveAsync(new OperationRateLimitingContext
        {
            Parameter = "138-0013 (8000)",
        });
        normalized.ShouldBe("13800138000");

        var key = await resolver.ResolveAsync(new OperationRateLimitingContext
        {
            Parameter = new string('1', 300),
        });
        key.ShouldNotBeNull();
        key.Length.ShouldBe(OperationRateLimitingPartitionKeys.MaxLength);
    }
}
