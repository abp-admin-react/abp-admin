using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Caching;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.DataScopes;

public abstract class CacheNameCollisionTests<TStartupModule> : AbpAdminDomainTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IDistributedCache<CacheItemShapeA> _cacheA;
    private readonly IDistributedCache<CacheItemShapeB> _cacheB;

    protected CacheNameCollisionTests()
    {
        _cacheA = GetRequiredService<IDistributedCache<CacheItemShapeA>>();
        _cacheB = GetRequiredService<IDistributedCache<CacheItemShapeB>>();
    }

    [Fact]
    public async Task Same_CacheName_Same_Key_Different_Shape_Should_Throw_On_Deserialize()
    {
        const string key = "collision-test-key";

        await _cacheA.SetAsync(key, new CacheItemShapeA
        {
            Name = "hello",
            Count = 42
        });

        var exception = await Record.ExceptionAsync(async () =>
        {
            await _cacheB.GetAsync(key);
        });

        if (exception == null)
        {
            var itemB = await _cacheB.GetAsync(key);
            itemB.ShouldNotBeNull();
            itemB.Title.ShouldBeNull();
            itemB.Amount.ShouldBe(0);
        }

        var cacheC = GetRequiredService<IDistributedCache<CacheItemShapeC>>();
        var exceptionC = await Record.ExceptionAsync(async () =>
        {
            await cacheC.GetAsync(key);
        });

        exceptionC.ShouldNotBeNull(
            "两个类型打同一个 [CacheName] 时，用同一个业务键读取应当读到对方的字节。" +
            "如果这里没抛异常，说明键空间在某一层被隔离了，需要重新评估「模拟 schema 变更」验收项的分档。");
    }
}

[CacheName("CollisionTest")]
public class CacheItemShapeA
{
    public string? Name { get; set; }
    public int Count { get; set; }
}

[CacheName("CollisionTest")]
public class CacheItemShapeB
{
    public string? Title { get; set; }
    public decimal Amount { get; set; }
}

[CacheName("CollisionTest")]
public class CacheItemShapeC
{
    public string? Name { get; set; }
    public string? Count { get; set; }
}
