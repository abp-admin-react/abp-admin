using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Medallion.Threading;
using Medallion.Threading.Redis;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AbpAdmin.DependencyInjection;

public class HostServiceGraphValidationTests
{
    private static readonly IReadOnlyList<ToleratedCaptiveDependency> ToleratedCaptiveDependencies = [];

    private static readonly IReadOnlyList<ToleratedUnconstructibleRegistration> ToleratedUnconstructibleRegistrations = [];

    private const int MaxReportedFailures = 25;

    private static readonly Regex CaptiveDependencyPattern = new(
        @"Cannot consume scoped service '(?<scoped>[^']+)' from singleton '(?<singleton>[^']+)'",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex DescriptorPattern = new(
        @"^Error while validating the service descriptor '(?<descriptor>.+)': (?<detail>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly KeyValuePair<string, string?>[] RedisEnabledConfiguration =
    [
        new("Redis:IsEnabled", "true"),
        new("Redis:Configuration", "127.0.0.1:6399")
    ];

    private static readonly IReadOnlyList<RedisGatedRegistration> RedisGatedRegistrations =
    [
        new(
            $"{nameof(IDistributedLockProvider)} -> {nameof(RedisDistributedSynchronizationProvider)} (singleton factory)",
            descriptor => descriptor.ServiceType == typeof(IDistributedLockProvider)
                          && descriptor.Lifetime == ServiceLifetime.Singleton
                          && descriptor.ImplementationFactory != null),
        new(
            "SharedRedisConnection (container-owned singleton, shared lock/DP multiplexer)",
            descriptor => descriptor.Lifetime == ServiceLifetime.Singleton
                          && descriptor.ServiceType.Name == "SharedRedisConnection"
                          && descriptor.ImplementationFactory != null),
        new(
            "SharedRedisConnectionRegistration (idempotent shared lock configuration)",
            descriptor => descriptor.Lifetime == ServiceLifetime.Singleton
                          && descriptor.ServiceType.Name == "SharedRedisConnectionRegistration")
    ];

    [Fact]
    public async Task Host_Service_Graph_Should_Not_Contain_Captive_Dependencies()
    {
        var failures = ValidateWithMicrosoftDependencyInjection(await CreateHostServiceCollectionAsync());

        var unexpected = UntoleratedCaptiveDependencies(failures);

        unexpected.ShouldBeEmpty(BuildCaptiveDependencyMessage(unexpected, failures));
    }

    [Fact]
    public async Task Host_Service_Graph_Should_Be_Fully_Constructible_By_Microsoft_DependencyInjection()
    {
        var failures = ValidateWithMicrosoftDependencyInjection(await CreateHostServiceCollectionAsync());

        var unexpected = UntoleratedUnconstructibleRegistrations(failures);

        unexpected.ShouldBeEmpty(BuildUnconstructibleMessage(unexpected));
    }

    [Fact]
    public async Task Host_Service_Graph_Validation_Should_Detect_An_Injected_Captive_Dependency()
    {
        var services = await CreateHostServiceCollectionAsync();
        services.AddScoped<ScopedProbe>();
        services.AddSingleton<SingletonProbeCapturingScoped>();

        var failures = ValidateWithMicrosoftDependencyInjection(services);

        failures.ShouldContain(
            failure => failure.SingletonType == typeof(SingletonProbeCapturingScoped).FullName
                       && failure.ScopedType == typeof(ScopedProbe).FullName,
            $"{nameof(Host_Service_Graph_Should_Not_Contain_Captive_Dependencies)} is no longer " +
            "detecting anything. Either the host service collection came back empty, or MS.DI stopped " +
            $"reporting captive dependencies the way {nameof(CaptiveDependencyPattern)} expects.");
    }

    [Fact]
    public async Task Host_Service_Graph_Should_Be_Valid_With_Redis_Enabled()
    {
        var services = await CreateHostServiceCollectionAsync(RedisEnabledConfiguration);

        AssertRedisBranchReachedTheServiceCollection(services, await CreateHostServiceCollectionAsync());

        var lockProvider = services.Last(descriptor => descriptor.ServiceType == typeof(IDistributedLockProvider));
        lockProvider.ImplementationFactory.ShouldNotBeNull();

        var failures = ValidateWithMicrosoftDependencyInjection(services);

        var captiveDependencies = UntoleratedCaptiveDependencies(failures);
        var unconstructible = UntoleratedUnconstructibleRegistrations(failures);

        captiveDependencies.ShouldBeEmpty(BuildCaptiveDependencyMessage(captiveDependencies, failures));
        unconstructible.ShouldBeEmpty(BuildUnconstructibleMessage(unconstructible));
    }

    private static void AssertRedisBranchReachedTheServiceCollection(
        IServiceCollection redisEnabled,
        IServiceCollection redisDisabled)
    {
        var missing = RedisGatedRegistrations
            .Where(registration => !redisEnabled.Any(registration.Matches))
            .Select(registration => registration.Description)
            .ToList();

        missing.ShouldBeEmpty(
            "The Redis branch did not take effect. The registrations listed above never reached the " +
            "service collection, so this run validated no Redis registration at all and its result " +
            "says nothing about the Redis-enabled host. " +
            $"{nameof(AbpAdminHttpApiHostModule)}.ConfigureRedis adds them only when Redis:IsEnabled " +
            "is true and Redis:Configuration is non-empty, so check that the keys in " +
            $"{nameof(RedisEnabledConfiguration)} still match the ones ConfigureRedis reads, and that " +
            "the in-memory source is added after every source WebApplication.CreateBuilder registers " +
            "so that it wins the precedence order.");

        var alsoPresentWithRedisDisabled = RedisGatedRegistrations
            .Where(registration => redisDisabled.Any(registration.Matches))
            .Select(registration => registration.Description)
            .ToList();

        alsoPresentWithRedisDisabled.ShouldBeEmpty(
            "The registrations listed above are in the graph even with Redis disabled, so finding them " +
            "no longer distinguishes a working configuration override from a broken one and the check " +
            "before this one can be satisfied by the Redis-off graph. Narrow the predicates in " +
            $"{nameof(RedisGatedRegistrations)} until they match only what ConfigureRedis adds.");
    }

    [Fact]
    public async Task Host_Service_Graph_Should_Wire_T35_Email_And_Sms_Senders()
    {
        var development = await CreateHostServiceCollectionAsync();

        development.Last(descriptor => descriptor.ServiceType == typeof(Volo.Abp.Emailing.IEmailSender))
            .ImplementationType.ShouldBe(typeof(AbpAdmin.Mailing.FileEmlEmailSender));

        var production = await CreateHostServiceCollectionAsync(
            [new KeyValuePair<string, string?>("Mailing:UseRealSender", "true")]);
        production.Last(descriptor => descriptor.ServiceType == typeof(Volo.Abp.Emailing.IEmailSender))
            .ImplementationType.ShouldBe(typeof(Volo.Abp.MailKit.MailKitSmtpEmailSender));

        var smsDescriptors = development
            .Where(descriptor => descriptor.ServiceType == typeof(Volo.Abp.Sms.ISmsSender))
            .ToList();
        smsDescriptors.ShouldHaveSingleItem();
        smsDescriptors[0].ImplementationType.ShouldBe(typeof(AbpAdmin.Sms.SmsSenderResolver));
    }

    private static Task<IServiceCollection> CreateHostServiceCollectionAsync(
        IEnumerable<KeyValuePair<string, string?>>? configurationOverrides = null)
    {
        return HostUnderTest.CreateServiceCollectionAsync(configurationOverrides);
    }

    private static IReadOnlyList<ValidationFailure> UntoleratedCaptiveDependencies(
        IReadOnlyList<ValidationFailure> failures)
    {
        return failures
            .Where(failure => failure.IsCaptiveDependency)
            .Where(failure => !ToleratedCaptiveDependencies.Any(tolerated => tolerated.Matches(failure)))
            .ToList();
    }

    private static IReadOnlyList<ValidationFailure> UntoleratedUnconstructibleRegistrations(
        IReadOnlyList<ValidationFailure> failures)
    {
        return failures
            .Where(failure => !failure.IsCaptiveDependency)
            .Where(failure => !ToleratedUnconstructibleRegistrations.Any(tolerated => tolerated.Matches(failure)))
            .ToList();
    }

    private static IReadOnlyList<ValidationFailure> ValidateWithMicrosoftDependencyInjection(IServiceCollection services)
    {
        var factory = new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        try
        {
            var provider = factory.CreateServiceProvider(factory.CreateBuilder(services));
            (provider as IDisposable)?.Dispose();
            return [];
        }
        catch (AggregateException exception)
        {
            return exception.InnerExceptions.Select(inner => ParseFailure(inner.Message)).ToList();
        }
    }

    private static ValidationFailure ParseFailure(string message)
    {
        var descriptorMatch = DescriptorPattern.Match(message);
        var captiveMatch = CaptiveDependencyPattern.Match(message);

        return new ValidationFailure(
            descriptorMatch.Success ? descriptorMatch.Groups["descriptor"].Value : message,
            descriptorMatch.Success ? descriptorMatch.Groups["detail"].Value : message,
            captiveMatch.Success ? captiveMatch.Groups["singleton"].Value : null,
            captiveMatch.Success ? captiveMatch.Groups["scoped"].Value : null);
    }

    private static string BuildCaptiveDependencyMessage(
        IReadOnlyList<ValidationFailure> violations,
        IReadOnlyList<ValidationFailure> allFailures)
    {
        var message = new StringBuilder();

        message.AppendLine(
            $"{violations.Count} captive dependency(ies) in the {nameof(AbpAdminHttpApiHostModule)} service graph.");
        message.AppendLine(
            "Each one is a singleton taking a scoped service through its constructor. It pins the " +
            "instance built on the root scope for the whole process while every request scope gets a " +
            "different one, and Autofac does this silently at runtime.");
        message.AppendLine();

        foreach (var (violation, index) in violations.Take(MaxReportedFailures).Select((x, i) => (x, i)))
        {
            message.AppendLine($"  [{index + 1}] singleton    {violation.SingletonType}");
            message.AppendLine($"      captured scoped {violation.ScopedType}");
            message.AppendLine($"      registration    {violation.Descriptor}");
        }

        AppendTruncationNotice(message, violations.Count);

        message.AppendLine();
        message.AppendLine("Fix each one, in order of preference:");
        message.AppendLine(
            "  1. Stop injecting the scoped service. Take IServiceScopeFactory and resolve it inside a " +
            "scope per operation, or reach it through LazyServiceProvider.");
        message.AppendLine(
            "  2. Give the consumer a shorter lifetime with IScopedDependency or ITransientDependency, " +
            "if it holds nothing that has to survive across requests.");
        message.AppendLine(
            $"  3. Only if the violation is upstream and unfixable here, add it to " +
            $"{nameof(ToleratedCaptiveDependencies)} with a reason and a revisit condition.");

        var unconstructible = allFailures.Count(failure => !failure.IsCaptiveDependency);
        if (unconstructible > 0)
        {
            message.AppendLine();
            message.AppendLine(
                $"Context: {unconstructible} further registration(s) could not be constructed by MS.DI " +
                $"at all, so their subgraphs were never lifetime-checked. See " +
                $"{nameof(Host_Service_Graph_Should_Be_Fully_Constructible_By_Microsoft_DependencyInjection)}.");
        }

        return message.ToString();
    }

    private static string BuildUnconstructibleMessage(IReadOnlyList<ValidationFailure> failures)
    {
        var message = new StringBuilder();

        message.AppendLine(
            $"{failures.Count} registration(s) in the {nameof(AbpAdminHttpApiHostModule)} service graph " +
            "cannot be constructed by MS.DI.");
        message.AppendLine(
            "This is not necessarily broken at runtime, because Autofac resolves more than MS.DI does. " +
            "It does mean MS.DI gave up on these registrations before checking their lifetimes, which " +
            $"narrows {nameof(Host_Service_Graph_Should_Not_Contain_Captive_Dependencies)}.");
        message.AppendLine();

        foreach (var (failure, index) in failures.Take(MaxReportedFailures).Select((x, i) => (x, i)))
        {
            message.AppendLine($"  [{index + 1}] registration {failure.Descriptor}");
            message.AppendLine($"      {failure.Detail}");
        }

        AppendTruncationNotice(message, failures.Count);

        message.AppendLine();
        message.AppendLine(
            "Either make the registration resolvable by MS.DI (usually a missing registration or a " +
            "constructor parameter only Autofac can supply), or, if it genuinely depends on Autofac, " +
            $"add it to {nameof(ToleratedUnconstructibleRegistrations)} with a reason and a revisit " +
            "condition.");

        return message.ToString();
    }

    private static void AppendTruncationNotice(StringBuilder message, int total)
    {
        if (total > MaxReportedFailures)
        {
            message.AppendLine($"  ... and {total - MaxReportedFailures} more.");
        }
    }

    private sealed record ValidationFailure(
        string Descriptor,
        string Detail,
        string? SingletonType,
        string? ScopedType)
    {
        public bool IsCaptiveDependency => SingletonType != null;

        public override string ToString()
        {
            return IsCaptiveDependency
                ? $"singleton {SingletonType} captured scoped {ScopedType}"
                : $"{Descriptor} -> {Detail}";
        }
    }

    private sealed record ToleratedCaptiveDependency(
        string SingletonType,
        string ScopedType,
        string Reason,
        string RevisitWhen)
    {
        public bool Matches(ValidationFailure failure)
        {
            return failure.SingletonType == SingletonType && failure.ScopedType == ScopedType;
        }
    }

    private sealed record ToleratedUnconstructibleRegistration(
        string Descriptor,
        string Reason,
        string RevisitWhen)
    {
        public bool Matches(ValidationFailure failure)
        {
            return failure.Descriptor == Descriptor;
        }
    }

    private sealed record RedisGatedRegistration(string Description, Func<ServiceDescriptor, bool> Matches)
    {
        public override string ToString() => Description;
    }

    private sealed class ScopedProbe;

    private sealed class SingletonProbeCapturingScoped(ScopedProbe scopedProbe)
    {
        public ScopedProbe ScopedProbe { get; } = scopedProbe;
    }
}
