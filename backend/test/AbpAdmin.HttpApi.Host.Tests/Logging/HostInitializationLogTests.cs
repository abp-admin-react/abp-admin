using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Volo.Abp.Logging;
using Xunit;

namespace AbpAdmin.Logging;

public class HostInitializationLogTests
{
    private static readonly IReadOnlyList<ExpectedInitializationWarning> ExpectedWarnings =
    [
        new(
            CategoryName: typeof(AbpAdminDomainModule).FullName!,
            Level: LogLevel.Warning,
            MessageMustContain: "FileEmlEmailSender",
            Reason:
                "T3.5 的设计要求：开发配置（appsettings.Development.json 的 Mailing:UseRealSender=false）下" +
                "邮件不真发，这条 Warning 让『邮件改落盘』在启动日志里可见而不是静默（规格 T3.5 第 3 步 b）。",
            RevisitWhen:
                "若开发环境改为默认真发邮件（删除 UseRealSender 开关或置 true），这条警告消失，" +
                "本条目需同步删除，否则 missing 断言会失败。")
    ];

    private const int MinimumInitLogEntries = 50;

    private const int MaxReportedEntries = 25;

    private const string InjectedWarningMessage =
        "Injected by " + nameof(Host_Initialization_Log_Inspection_Should_Detect_An_Injected_Warning) + ".";

    private static readonly KeyValuePair<string, string?>[] RedisEnabledConfiguration =
    [
        new("Redis:IsEnabled", "true"),
        new("Redis:Configuration", "127.0.0.1:1")
    ];

    [Fact]
    public async Task Host_Initialization_Log_Should_Contain_Only_The_Expected_Warnings()
    {
        var entries = await ReadInitializationLogAsync();

        AssertWarningsMatchExactly(entries, "the configuration as it ships");
    }

    [Fact]
    public async Task Host_Initialization_Log_Should_Contain_Only_The_Expected_Warnings_With_Redis_Enabled()
    {
        var entries = await ReadInitializationLogAsync(RedisEnabledConfiguration);

        AssertWarningsMatchExactly(entries, "Redis enabled");
    }

    [Fact]
    public async Task Host_Initialization_Log_Inspection_Should_Detect_An_Injected_Warning()
    {
        var builder = await HostUnderTest.CreateBuilderAsync(useAutofac: true);
        builder.Services.GetInitLogger<InjectedWarningProbe>().LogWarning(InjectedWarningMessage);

        var entries = await BuildContainerAndReadInitializationLogAsync(builder);

        UnexpectedWarnings(WarningsAndAbove(entries)).ShouldContain(
            entry => entry.CategoryName == typeof(InjectedWarningProbe).FullName
                     && entry.Message == InjectedWarningMessage,
            $"{nameof(Host_Initialization_Log_Should_Contain_Only_The_Expected_Warnings)} is no longer " +
            "detecting anything. Either the initialization log came back empty, or ABP stopped " +
            $"buffering entries the way {nameof(BuildContainerAndReadInitializationLogAsync)} reads " +
            "them.");
    }

    private static void AssertWarningsMatchExactly(
        IReadOnlyList<InitializationLogEntry> entries,
        string scenario)
    {
        entries.Count.ShouldBeGreaterThanOrEqualTo(
            MinimumInitLogEntries,
            $"Only {entries.Count} initialization log entry(ies) were read with {scenario}, which is " +
            $"below the {MinimumInitLogEntries} this test needs before it can claim anything. A " +
            "verdict about warnings in a log nobody managed to read is meaningless, so this fails " +
            "instead of reporting success. Check that the Autofac container is still being built " +
            "before the entries are read, and that nothing has already drained the buffer.");

        var warnings = WarningsAndAbove(entries);

        var unexpected = UnexpectedWarnings(warnings);
        var missing = ExpectedWarnings.Where(candidate => !warnings.Any(candidate.Matches)).ToList();

        unexpected.ShouldBeEmpty(BuildUnexpectedMessage(unexpected, scenario));
        missing.ShouldBeEmpty(BuildMissingMessage(missing, warnings, scenario));
    }

    private static IReadOnlyList<InitializationLogEntry> UnexpectedWarnings(
        IReadOnlyList<InitializationLogEntry> warnings)
    {
        return warnings
            .Where(entry => !ExpectedWarnings.Any(candidate => candidate.Matches(entry)))
            .ToList();
    }

    private static IReadOnlyList<InitializationLogEntry> WarningsAndAbove(
        IReadOnlyList<InitializationLogEntry> entries)
    {
        return entries
            .Where(entry => entry.Level >= LogLevel.Warning && entry.Level != LogLevel.None)
            .ToList();
    }

    private static async Task<IReadOnlyList<InitializationLogEntry>> ReadInitializationLogAsync(
        IEnumerable<KeyValuePair<string, string?>>? configurationOverrides = null)
    {
        var builder = await HostUnderTest.CreateBuilderAsync(configurationOverrides, useAutofac: true);

        return await BuildContainerAndReadInitializationLogAsync(builder);
    }

    private static async Task<IReadOnlyList<InitializationLogEntry>> BuildContainerAndReadInitializationLogAsync(
        WebApplicationBuilder builder)
    {
        var initLoggerFactory = builder.Services.GetSingletonInstance<IInitLoggerFactory>();

        await using var app = builder.Build();

        return initLoggerFactory
            .GetAllEntries()
            .Select(entry => new InitializationLogEntry(entry.CategoryName, entry.LogLevel, entry.Message))
            .ToList();
    }

    private static string BuildUnexpectedMessage(
        IReadOnlyList<InitializationLogEntry> unexpected,
        string scenario)
    {
        var message = new StringBuilder();

        message.AppendLine(
            $"{unexpected.Count} unexpected initialization-time warning(s) with {scenario}.");
        message.AppendLine(
            "ABP buffers these in memory and only flushes them at app.InitializeApplicationAsync(), " +
            "so they will not appear in any log if startup fails before that point. This test is " +
            "where they are meant to be noticed.");
        message.AppendLine();

        foreach (var (entry, index) in unexpected.Take(MaxReportedEntries).Select((x, i) => (x, i)))
        {
            message.AppendLine($"  [{index + 1}] {entry.Level,-8} {entry.CategoryName}");
            message.AppendLine($"      {entry.Message}");
        }

        AppendTruncationNotice(message, unexpected.Count);

        message.AppendLine();
        message.AppendLine(
            "Fix the cause. Only if it is genuinely upstream and unfixable here, add an entry to " +
            $"{nameof(ExpectedWarnings)} with a reason and a revisit condition, and keep it narrow enough " +
            "that it cannot also match some other warning from the same category.");

        return message.ToString();
    }

    private static string BuildMissingMessage(
        IReadOnlyList<ExpectedInitializationWarning> missing,
        IReadOnlyList<InitializationLogEntry> warnings,
        string scenario)
    {
        var message = new StringBuilder();

        message.AppendLine(
            $"{missing.Count} declared initialization-time warning(s) did not appear with {scenario}.");
        message.AppendLine(
            "This half of the comparison exists so the test cannot go green by observing nothing. " +
            "Either the warning was fixed, in which case delete the entry, or the reading of the " +
            "initialization log has stopped working, in which case the other half of this " +
            "comparison is no longer checking anything.");
        message.AppendLine();

        foreach (var (candidate, index) in missing.Take(MaxReportedEntries).Select((x, i) => (x, i)))
        {
            message.AppendLine($"  [{index + 1}] {candidate}");
        }

        AppendTruncationNotice(message, missing.Count);

        message.AppendLine();
        message.AppendLine(
            $"{warnings.Count} warning(s) were actually present:");

        foreach (var entry in warnings.Take(MaxReportedEntries))
        {
            message.AppendLine($"  {entry}");
        }

        AppendTruncationNotice(message, warnings.Count);

        message.AppendLine();
        message.AppendLine(
            $"If ABP merely reworded the message, loosen the entry in {nameof(ExpectedWarnings)} rather than " +
            "removing it.");

        return message.ToString();
    }

    private static void AppendTruncationNotice(StringBuilder message, int total)
    {
        if (total > MaxReportedEntries)
        {
            message.AppendLine($"  ... and {total - MaxReportedEntries} more.");
        }
    }

    private sealed record InitializationLogEntry(string CategoryName, LogLevel Level, string Message)
    {
        public override string ToString() => $"[{Level}] {CategoryName}: {Message}";
    }

    private sealed record ExpectedInitializationWarning(
        string CategoryName,
        LogLevel Level,
        string MessageMustContain,
        string Reason,
        string RevisitWhen)
    {
        public bool Matches(InitializationLogEntry entry)
        {
            return entry.CategoryName == CategoryName
                   && entry.Level == Level
                   && entry.Message.Contains(MessageMustContain, StringComparison.Ordinal);
        }

        public override string ToString()
        {
            return $"[{Level}] {CategoryName} containing '{MessageMustContain}'";
        }
    }

    private sealed class InjectedWarningProbe;
}
