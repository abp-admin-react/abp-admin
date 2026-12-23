using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NSubstitute;
using Shouldly;
using Volo.Abp.Identity;
using Xunit;

namespace AbpAdmin.HealthChecks;

public class DatabaseHealthCheckTests
{
    [Fact]
    public async Task Stalled_driver_should_not_hold_the_response_or_accumulate_queries()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync();
        var roles = Substitute.For<IIdentityRoleRepository>();
        var pending = new TaskCompletionSource<List<IdentityRole>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        roles.GetListAsync(sorting: nameof(IdentityRole.Id), maxResultCount: 1,
                cancellationToken: Arg.Any<CancellationToken>())
            .Returns(_ => Interlocked.Increment(ref calls) == 1 ? pending.Task : Task.FromResult(new List<IdentityRole>()));
        services.AddSingleton(roles);
        await using var provider = services.BuildServiceProvider();
        var checks = provider.GetRequiredService<HealthCheckService>();
        Task<HealthReport> ProbeAsync() => checks.CheckHealthAsync(check => check.Tags.Contains("database"));
        try
        {
            var reports = await Task.WhenAll(ProbeAsync(), ProbeAsync()).WaitAsync(TimeSpan.FromSeconds(5));
            foreach (var report in reports)
                report.Status.ShouldBe(HealthStatus.Unhealthy);
            calls.ShouldBe(1);
        }
        finally
        {
            pending.TrySetResult([]);
        }

        (await ProbeAsync()).Status.ShouldBe(HealthStatus.Healthy);
        calls.ShouldBe(2);
    }

    [Fact]
    public async Task Database_probe_should_cancel_a_stalled_query_before_the_compose_deadline()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync();
        var roles = Substitute.For<IIdentityRoleRepository>();
        CancellationToken queryToken = default;
        roles.GetListAsync(sorting: nameof(IdentityRole.Id), maxResultCount: 1,
                cancellationToken: Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                queryToken = call.Arg<CancellationToken>();
                await Task.Delay(TimeSpan.FromSeconds(10), queryToken);
                return new List<IdentityRole>();
            });
        services.AddSingleton(roles);
        await using var provider = services.BuildServiceProvider();
        var checks = provider.GetRequiredService<HealthCheckService>();
        var report = await checks.CheckHealthAsync(check => check.Tags.Contains("database"))
            .WaitAsync(TimeSpan.FromSeconds(5));

        queryToken.IsCancellationRequested.ShouldBeTrue();
        var entry = report.Entries["AbpAdmin DbContext Check"];
        entry.Status.ShouldBe(HealthStatus.Unhealthy);
        entry.Exception.ShouldBeNull();
    }
}
