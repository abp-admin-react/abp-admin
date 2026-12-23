using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Users;
using Xunit;

namespace AbpAdmin.RateLimiting;

public abstract class PreventDuplicateSubmitTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private const string SimulatedFailureCode = "AbpAdmin:Test:SimulatedFailure";

    private readonly PreventDuplicateSubmitTestService _testService;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    protected PreventDuplicateSubmitTests()
    {
        _testService = GetRequiredService<PreventDuplicateSubmitTestService>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private static string RandomArg() => Guid.NewGuid().ToString("N")[..8];

    private IDisposable ChangeCurrentUser(Guid userId) =>
        _currentPrincipalAccessor.Change(new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, userId.ToString()),
            new Claim(AbpClaimTypes.UserName, "user-" + userId.ToString("N")[..8]),
        })));

    private static DuplicateSubmitTestInput CreateInput(string suffix) => new("资源" + suffix, "DUP" + suffix);

    [Fact]
    public async Task Same_Arguments_Second_Submit_Should_Be_Rejected()
    {
        var input = CreateInput(RandomArg());

        var first = await _testService.CreateAsync(input);
        first.ShouldNotBe(Guid.Empty);

        var second = await Should.ThrowAsync<BusinessException>(() => _testService.CreateAsync(input));
        second.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.DuplicateSubmit);
        second.Data["IntervalSeconds"].ShouldBe(5);
    }

    [Fact]
    public async Task Different_Arguments_Should_Not_Interfere()
    {
        var first = await _testService.CreateAsync(CreateInput(RandomArg()));
        var second = await _testService.CreateAsync(CreateInput(RandomArg()));

        first.ShouldNotBe(Guid.Empty);
        second.ShouldNotBe(Guid.Empty);
        first.ShouldNotBe(second);
    }

    [Fact]
    public async Task Exception_Should_Release_Window_Immediately()
    {
        var arg = RandomArg();

        var first = await Should.ThrowAsync<BusinessException>(() => _testService.FailOnceAsync(arg));
        first.Code.ShouldBe(SimulatedFailureCode);

        await _testService.FailOnceAsync(arg);
    }

    [Fact]
    public async Task Exception_Should_Keep_Window_When_DeleteKeyOnException_False()
    {
        var arg = RandomArg();

        var first = await Should.ThrowAsync<BusinessException>(() => _testService.FailAlwaysKeepsWindowAsync(arg));
        first.Code.ShouldBe(SimulatedFailureCode);

        var second = await Should.ThrowAsync<BusinessException>(() => _testService.FailAlwaysKeepsWindowAsync(arg));
        second.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.DuplicateSubmit);
    }

    [Fact]
    public async Task Argument_Scope_Should_Ignore_Other_Parameters()
    {
        var orderNo = RandomArg();

        await _testService.ByOrderNoAsync(orderNo, "first");
        var duplicate = await Should.ThrowAsync<BusinessException>(
            () => _testService.ByOrderNoAsync(orderNo, "second"));
        duplicate.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.DuplicateSubmit);

        await _testService.ByOrderNoAsync(RandomArg(), "first");
    }

    [Fact]
    public async Task Global_Scope_Should_Reject_Across_Users_End_To_End()
    {
        var arg = RandomArg();

        await _testService.GlobalOkAsync(arg);

        var otherUser = Guid.NewGuid();
        using (ChangeCurrentUser(otherUser))
        {
            var rejected = await Should.ThrowAsync<BusinessException>(() => _testService.GlobalOkAsync(arg));
            rejected.Code.ShouldBe(AbpAdminDomainErrorCodes.RateLimiting.DuplicateSubmit);
        }
    }

    [Fact]
    public async Task User_Scope_Should_Allow_Across_Users_End_To_End()
    {
        var arg = RandomArg();

        await _testService.UserOkAsync(arg);

        using (ChangeCurrentUser(Guid.NewGuid()))
        {
            await _testService.UserOkAsync(arg);
        }
    }

    [Fact]
    public async Task Concurrent_First_Beat_Should_Allow_Only_One()
    {
        var arg = RandomArg();
        const int attempts = 8;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, attempts)
            .Select(_ => Task.Run(async () =>
            {
                await gate.Task;
                try
                {
                    await _testService.OkAsync(arg);
                    return "ok";
                }
                catch (BusinessException ex) when (ex.Code == AbpAdminDomainErrorCodes.RateLimiting.DuplicateSubmit)
                {
                    return "rejected";
                }
            }))
            .ToArray();
        gate.SetResult();

        var outcomes = await Task.WhenAll(tasks);

        outcomes.Count(o => o == "ok").ShouldBe(1);
        outcomes.Count(o => o == "rejected").ShouldBe(attempts - 1);
    }

    [Fact]
    public async Task Lock_Timeout_Should_Throw_Infra_Exception_Not_DuplicateSubmit()
    {
        var arg = RandomArg();
        var method = typeof(PreventDuplicateSubmitTestService).GetMethod(
            nameof(PreventDuplicateSubmitTestService.OkAsync))!;
        var key = PreventDuplicateSubmitInterceptor.CalculateCacheKey(
            GetRequiredService<ICurrentUser>().Id?.ToString(), method, new object?[] { arg });
        var lockKey = $"{key}:lock:{GetRequiredService<ICurrentTenant>().Id?.ToString() ?? "host"}";

        await using (await GetRequiredService<IAbpDistributedLock>().TryAcquireAsync(lockKey, TimeSpan.FromSeconds(30)))
        {
            var ex = await Should.ThrowAsync<AbpException>(() => _testService.OkAsync(arg));
            ex.ShouldBeOfType(typeof(AbpException));
        }
    }

    [Fact]
    public async Task Window_Should_Expire_After_Interval()
    {
        var arg = RandomArg();

        await _testService.OkAsync(arg);
        await Should.ThrowAsync<BusinessException>(() => _testService.OkAsync(arg));

        await Task.Delay(2500);
        await _testService.OkAsync(arg);
    }

    [Fact]
    public void Global_Scope_Key_Should_Ignore_User_While_User_Scope_Should_Not()
    {
        var method = typeof(PreventDuplicateSubmitTestService).GetMethod(nameof(PreventDuplicateSubmitTestService.OkAsync))!;
        var args = new object?[] { "shared" };

        var userKey1 = PreventDuplicateSubmitInterceptor.CalculateCacheKey("user-1", method, args);
        var userKey2 = PreventDuplicateSubmitInterceptor.CalculateCacheKey("user-2", method, args);
        userKey1.ShouldNotBe(userKey2);

        var globalKey1 = PreventDuplicateSubmitInterceptor.CalculateCacheKey(
            "user-1", method, args, PreventDuplicateSubmitScope.Global);
        var globalKey2 = PreventDuplicateSubmitInterceptor.CalculateCacheKey(
            "user-2", method, args, PreventDuplicateSubmitScope.Global);
        globalKey1.ShouldBe(globalKey2);
    }

    [Fact]
    public async Task Argument_Scope_Misconfiguration_Should_Fail_Fast()
    {
        await Should.ThrowAsync<ArgumentException>(() => _testService.MissingArgumentNameAsync(RandomArg()));
        await Should.ThrowAsync<ArgumentException>(() => _testService.WrongArgumentNameAsync(RandomArg()));
        await Should.ThrowAsync<ArgumentException>(() => _testService.MisconfiguredScopeAsync(RandomArg()));
        await Should.ThrowAsync<ArgumentException>(() => _testService.ByOrderNoAsync(null!, "note"));
    }
}

public class PreventDuplicateSubmitTestService : ApplicationService
{
    private int _failCalls;

    [PreventDuplicateSubmit]
    public virtual Task<Guid> CreateAsync(DuplicateSubmitTestInput input)
    {
        return Task.FromResult(Guid.NewGuid());
    }

    [PreventDuplicateSubmit(2)]
    public virtual Task OkAsync(string arg)
    {
        return Task.CompletedTask;
    }

    [PreventDuplicateSubmit(2)]
    public virtual Task FailOnceAsync(string arg)
    {
        _failCalls++;
        if (_failCalls == 1)
        {
            throw new BusinessException("AbpAdmin:Test:SimulatedFailure");
        }

        return Task.CompletedTask;
    }

    [PreventDuplicateSubmit(2, DeleteKeyOnException = false)]
    public virtual Task FailAlwaysKeepsWindowAsync(string arg)
    {
        throw new BusinessException("AbpAdmin:Test:SimulatedFailure");
    }

    [PreventDuplicateSubmit(2, Scope = PreventDuplicateSubmitScope.Argument, ArgumentName = "orderNo")]
    public virtual Task ByOrderNoAsync(string orderNo, string note)
    {
        return Task.CompletedTask;
    }

    [PreventDuplicateSubmit(2, Scope = PreventDuplicateSubmitScope.Global)]
    public virtual Task GlobalOkAsync(string arg)
    {
        return Task.CompletedTask;
    }

    [PreventDuplicateSubmit(2, Scope = PreventDuplicateSubmitScope.User)]
    public virtual Task UserOkAsync(string arg)
    {
        return Task.CompletedTask;
    }

    [PreventDuplicateSubmit(2, Scope = PreventDuplicateSubmitScope.Argument)]
    public virtual Task MissingArgumentNameAsync(string arg)
    {
        return Task.CompletedTask;
    }

    [PreventDuplicateSubmit(2, Scope = PreventDuplicateSubmitScope.Argument, ArgumentName = "notExist")]
    public virtual Task WrongArgumentNameAsync(string arg)
    {
        return Task.CompletedTask;
    }

    [PreventDuplicateSubmit(2, ArgumentName = "arg")]
    public virtual Task MisconfiguredScopeAsync(string arg)
    {
        return Task.CompletedTask;
    }
}

public sealed record DuplicateSubmitTestInput(string Name, string Code);
