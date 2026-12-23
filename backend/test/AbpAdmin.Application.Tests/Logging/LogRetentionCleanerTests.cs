using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.OperationLogs;
using Shouldly;
using Volo.Abp.AuditLogging;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Linq;
using Volo.Abp.Modularity;
using Volo.Abp.Timing;
using Xunit;

namespace AbpAdmin.Logging;

public abstract class LogRetentionCleanerTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private const string OpMarker = "保留期清理";
    private const string AuditMarker = "LogRetentionTests";

    private readonly LogRetentionCleaner _cleaner;
    private readonly IRepository<OperationLog, Guid> _operationLogRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IClock _clock;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IDataFilter _dataFilter;

    protected LogRetentionCleanerTests()
    {
        _cleaner = GetRequiredService<LogRetentionCleaner>();
        _operationLogRepository = GetRequiredService<IRepository<OperationLog, Guid>>();
        _auditLogRepository = GetRequiredService<IAuditLogRepository>();
        _clock = GetRequiredService<IClock>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _asyncExecuter = GetRequiredService<IAsyncQueryableExecuter>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    [Fact]
    public async Task Zero_Retention_Disables_Cleanup()
    {
        var now = _clock.Now;
        await InsertOperationLogAsync(now.AddDays(-365));
        await InsertAuditLogAsync(now.AddDays(-365));

        var removed = await _cleaner.CleanAsync(new LogRetentionOptions
        {
            OperationLogRetentionDays = 0,
            AuditLogRetentionDays = 0,
        });

        removed.ShouldBe(0);
        (await CountOperationLogsAsync()).ShouldBe(1);
        (await CountAuditLogsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Expired_Logs_Deleted_While_Recent_Kept()
    {
        var now = _clock.Now;
        await InsertOperationLogAsync(now.AddDays(-91));
        await InsertOperationLogAsync(now.AddDays(-1));
        await InsertAuditLogAsync(now.AddDays(-91));
        await InsertAuditLogAsync(now.AddDays(-1));

        var removed = await _cleaner.CleanAsync(new LogRetentionOptions
        {
            OperationLogRetentionDays = 90,
            AuditLogRetentionDays = 90,
        });

        removed.ShouldBe(2);
        (await CountOperationLogsAsync()).ShouldBe(1);
        (await CountAuditLogsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Expired_Tenant_Scoped_Rows_Are_Also_Deleted()
    {
        var now = _clock.Now;
        var tenantId = Guid.NewGuid();
        await InsertOperationLogAsync(now.AddDays(-91), tenantId);
        await InsertAuditLogAsync(now.AddDays(-91), tenantId);

        var removed = await _cleaner.CleanAsync(new LogRetentionOptions
        {
            OperationLogRetentionDays = 90,
            AuditLogRetentionDays = 90,
        });

        removed.ShouldBe(2);
        (await CountOperationLogsAsync(includeTenantRows: true)).ShouldBe(0);
        (await CountAuditLogsAsync(includeTenantRows: true)).ShouldBe(0);
    }

    [Fact]
    public async Task Negative_BatchSize_Is_Idle_Not_Fatal()
    {
        var now = _clock.Now;
        await InsertOperationLogAsync(now.AddDays(-91));

        var removed = await _cleaner.CleanAsync(new LogRetentionOptions
        {
            OperationLogRetentionDays = 90,
            BatchSize = -1,
        });

        removed.ShouldBe(0);
        (await CountOperationLogsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task More_Audit_Rows_Than_BatchSize_Are_All_Removed()
    {
        var now = _clock.Now;
        for (var i = 0; i < 5; i++)
        {
            await InsertAuditLogAsync(now.AddDays(-31 - i));
        }

        var removed = await _cleaner.CleanAsync(new LogRetentionOptions
        {
            OperationLogRetentionDays = 0,
            AuditLogRetentionDays = 30,
            BatchSize = 2,
        });

        removed.ShouldBe(5);
        (await CountAuditLogsAsync()).ShouldBe(0);
    }

    private Task InsertOperationLogAsync(DateTime executionTime, Guid? tenantId = null)
        => WithUnitOfWorkAsync(() => _operationLogRepository.InsertAsync(new OperationLog(
            _guidGenerator.Create(),
            OpMarker,
            OpMarker,
            userId: null,
            userName: null,
            tenantId: tenantId,
            bizId: null,
            action: "保留期清理用例",
            extra: null,
            success: true,
            errorMessage: null,
            requestMethod: null,
            requestUrl: null,
            clientIpAddress: null,
            userAgent: null,
            correlationId: null,
            duration: 0,
            executionTime: executionTime)));

    private Task InsertAuditLogAsync(DateTime executionTime, Guid? tenantId = null)
        => WithUnitOfWorkAsync(() => _auditLogRepository.InsertAsync(new AuditLog(
            _guidGenerator.Create(),
            AuditMarker,
            null, null, tenantId, null,
            executionTime,
            0,
            null, null, null, null, null, null, null,
            null,
            null, null, null, null,
            new ExtraPropertyDictionary(),
            new List<EntityChange>(),
            new List<AuditLogAction>(),
            null, null)));

    private Task<int> CountOperationLogsAsync(bool includeTenantRows = false)
        => WithUnitOfWorkAsync(async () =>
        {
            using (includeTenantRows ? _dataFilter.Disable<Volo.Abp.MultiTenancy.IMultiTenant>() : null)
            {
                var queryable = await _operationLogRepository.GetQueryableAsync();
                return await _asyncExecuter.CountAsync(queryable.Where(x => x.Type == OpMarker));
            }
        });

    private Task<int> CountAuditLogsAsync(bool includeTenantRows = false)
        => WithUnitOfWorkAsync(async () =>
        {
            using (includeTenantRows ? _dataFilter.Disable<Volo.Abp.MultiTenancy.IMultiTenant>() : null)
            {
                var queryable = await _auditLogRepository.GetQueryableAsync();
                return await _asyncExecuter.CountAsync(queryable.Where(x => x.ApplicationName == AuditMarker));
            }
        });
}
