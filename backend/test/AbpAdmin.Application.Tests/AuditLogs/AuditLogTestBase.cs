using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MiniExcelLibs;
using Volo.Abp.AuditLogging;
using Volo.Abp.Data;
using Volo.Abp.Modularity;

namespace AbpAdmin.AuditLogs;

public abstract class AuditLogTestBase<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    protected static readonly Guid AdminUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    protected async Task<AuditLog> CreateAuditLogAsync(
        DateTime executionTime,
        string url,
        int executionDuration = 100,
        int? httpStatusCode = 200,
        string? exceptions = null,
        string? userName = "admin",
        List<EntityChange>? entityChanges = null,
        Guid? id = null)
    {
        var log = new AuditLog(
            id ?? Guid.NewGuid(),
            applicationName: "AbpAdmin.Tests",
            tenantId: null,
            tenantName: null,
            userId: AdminUserId,
            userName: userName,
            executionTime: executionTime,
            executionDuration: executionDuration,
            clientIpAddress: "127.0.0.1",
            clientName: null,
            clientId: null,
            correlationId: Guid.NewGuid().ToString("N"),
            browserInfo: null,
            httpMethod: "GET",
            url: url,
            httpStatusCode: httpStatusCode,
            impersonatorUserId: null,
            impersonatorUserName: null,
            impersonatorTenantId: null,
            impersonatorTenantName: null,
            extraPropertyDictionary: new ExtraPropertyDictionary(),
            entityChanges: entityChanges ?? new List<EntityChange>(),
            actions: new List<AuditLogAction>(),
            exceptions: exceptions,
            comments: null);

        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IAuditLogRepository>().InsertAsync(log);
        });

        return log;
    }

    protected static List<IDictionary<string, object>> ParseExcelRows(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return stream.Query(useHeaderRow: true)
            .Cast<IDictionary<string, object>>()
            .ToList();
    }
}
