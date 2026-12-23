using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.OperationLogs;

public abstract class OperationLogParseFunctionTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IGuidGenerator _guidGenerator;
    private readonly IIdentityUserRepository _userRepository;
    private readonly UserOperationLogParseFunction _userFunction;

    protected OperationLogParseFunctionTests()
    {
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _userRepository = GetRequiredService<IIdentityUserRepository>();
        _userFunction = GetRequiredService<UserOperationLogParseFunction>();
    }

    [Fact]
    public async Task Should_Resolve_User_Name()
    {
        var userId = _guidGenerator.Create();
        await WithUnitOfWorkAsync(async () =>
        {
            await _userRepository.InsertAsync(new IdentityUser(userId, "parse-fn-user", "parse-fn-user@test.local"));
        });

        (await _userFunction.ResolveAsync(userId)).ShouldBe("parse-fn-user");
    }

    [Fact]
    public async Task Unknown_Id_Falls_Back_To_Marker()
    {
        var missing = _guidGenerator.Create();
        var resolved = await _userFunction.ResolveAsync(missing);

        resolved.ShouldNotBeNull();
        resolved.ShouldStartWith("未知(");
        resolved.ShouldContain(missing.ToString()[..8]);
    }

    [Fact]
    public async Task Collection_Input_Resolves_Each_Item()
    {
        var user1 = _guidGenerator.Create();
        var user2 = _guidGenerator.Create();
        var missing = _guidGenerator.Create();
        await WithUnitOfWorkAsync(async () =>
        {
            await _userRepository.InsertAsync(new IdentityUser(user1, "parse-fn-a", "parse-fn-a@test.local"));
            await _userRepository.InsertAsync(new IdentityUser(user2, "parse-fn-b", "parse-fn-b@test.local"));
        });

        var resolved = await _userFunction.ResolveAsync(new List<object>
        {
            user1,
            user2.ToString(),
            missing,
        });

        resolved.ShouldBe($"parse-fn-a, parse-fn-b, 未知({missing.ToString()[..8]})");
    }

    [Fact]
    public async Task Non_Id_Value_Renders_As_Is_Instead_Of_Dropping()
    {
        (await _userFunction.ResolveAsync("admin-not-a-guid")).ShouldBe("admin-not-a-guid");
        (await _userFunction.ResolveAsync(null)).ShouldBeNull();
    }

    [Fact]
    public async Task Cache_Hit_Should_Return_Stale_Name_Within_Ttl()
    {
        var userId = _guidGenerator.Create();
        await WithUnitOfWorkAsync(() =>
            _userRepository.InsertAsync(new IdentityUser(userId, "parse-fn-old", "parse-fn-old@test.local")));

        (await _userFunction.ResolveAsync(userId)).ShouldBe("parse-fn-old");

        var userManager = GetRequiredService<IdentityUserManager>();
        await WithUnitOfWorkAsync(async () =>
        {
            var user = await userManager.GetByIdAsync(userId);
            (await userManager.SetUserNameAsync(user, "parse-fn-new")).Succeeded.ShouldBeTrue();
        });

        (await _userFunction.ResolveAsync(userId)).ShouldBe("parse-fn-old");
    }

    [Fact]
    public async Task Unknown_Fallback_Should_Be_Stable_Across_Calls()
    {
        var missing = _guidGenerator.Create();
        var first = await _userFunction.ResolveAsync(missing);
        var second = await _userFunction.ResolveAsync(missing);
        first.ShouldBe(second);
        first.ShouldStartWith("未知(");
    }

    [Theory]
    [InlineData(20, false)]
    [InlineData(21, true)]
    public async Task Collection_Cap_Should_Append_Ellipsis_Only_When_Truncated(int count, bool expectEllipsis)
    {
        var ids = Enumerable.Range(0, count)
            .Select(_ => _guidGenerator.Create())
            .Cast<object>()
            .ToList();

        var resolved = await _userFunction.ResolveAsync(ids);

        resolved.ShouldNotBeNull();
        resolved.EndsWith("…").ShouldBe(expectEllipsis);
        resolved.Count(x => x == ',').ShouldBe(expectEllipsis ? 20 : 19);
    }

    private sealed class ThrowingParseFunction : OperationLogParseFunctionBase
    {
        public override string Name => "throwing";

        public ThrowingParseFunction(Volo.Abp.Caching.IDistributedCache<OperationLogNameCacheItem> cache)
            : base(cache)
        {
        }

        protected override ValueTask<string?> FindNameAsync(Guid id)
            => throw new InvalidOperationException("仓储故障");
    }

    [Fact]
    public async Task Base_Class_Should_Swallow_FindName_Exceptions()
    {
        var function = new ThrowingParseFunction(
            GetRequiredService<Volo.Abp.Caching.IDistributedCache<OperationLogNameCacheItem>>());
        (await function.ResolveAsync(Guid.NewGuid())).ShouldBeNull();
    }
}
