using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AbpAdmin.Imaging;

public class ImageProcessingThrottleTests
{
    [Fact]
    public async Task Should_Execute_Action_And_Return_Result()
    {
        using var throttle = new ImageProcessingThrottle(Options.Create(new AbpAdminImagingOptions()));

        var result = await throttle.ExecuteAsync(_ => Task.FromResult(42));

        result.ShouldBe(42);
    }

    [Fact]
    public async Task Should_Throw_Busy_When_Semaphore_Is_Held_Beyond_ProcessTimeout()
    {
        using var throttle = new ImageProcessingThrottle(Options.Create(new AbpAdminImagingOptions
        {
            MaxDegreeOfParallelism = 1,
            ProcessTimeout = TimeSpan.FromMilliseconds(300)
        }));

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = throttle.ExecuteAsync(_ => gate.Task.ContinueWith(_ => 1));

        await Task.Delay(100);

        var exception = await Should.ThrowAsync<AbpAdminImageProcessingBusyException>(
            () => throttle.ExecuteAsync(_ => Task.FromResult(2)));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Imaging.ImageProcessingBusy);
        exception.RetryAfterSeconds.ShouldBeGreaterThanOrEqualTo(1);
        exception.HttpStatusCode.ShouldBe(503);

        gate.SetResult();
        (await first).ShouldBe(1);
    }
}
