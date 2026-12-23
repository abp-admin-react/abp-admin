using System;
using System.Threading;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Modularity;
using Volo.Abp.Threading;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.OperationLogs;

public abstract class OperationLogWriterTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IOperationLogWriter _writer;
    private readonly IRepository<OperationLog, Guid> _repository;

    protected OperationLogWriterTests()
    {
        _writer = GetRequiredService<IOperationLogWriter>();
        _repository = GetRequiredService<IRepository<OperationLog, Guid>>();
    }

    [Fact]
    public async Task Overlong_Fields_Are_Truncated_Not_Dropped()
    {
        var entry = new OperationLogEntry
        {
            Type = "测试模块",
            SubType = "超长输入",
            Action = new string('长', OperationLogConsts.MaxActionLength + 500),
            ErrorMessage = new string('误', OperationLogConsts.MaxErrorMessageLength + 500),
            UserAgent = new string('U', OperationLogConsts.MaxUserAgentLength + 100),
            RequestUrl = "/" + new string('u', OperationLogConsts.MaxRequestUrlLength + 100),
            Success = false,
        };

        await _writer.WriteAsync(entry);

        var log = await FindSingleAsync(SubType: "超长输入");
        log.ShouldNotBeNull();
        log.Action!.Length.ShouldBe(OperationLogConsts.MaxActionLength);
        log.Action!.EndsWith('…').ShouldBeTrue();
        log.ErrorMessage!.Length.ShouldBe(OperationLogConsts.MaxErrorMessageLength);
        log.UserAgent!.Length.ShouldBe(OperationLogConsts.MaxUserAgentLength);
        log.RequestUrl!.Length.ShouldBe(OperationLogConsts.MaxRequestUrlLength);
    }

    [Fact]
    public async Task Overlong_Type_SubType_Are_Truncated_Not_Dropped()
    {
        var entry = new OperationLogEntry
        {
            Type = new string('类', OperationLogConsts.MaxTypeLength + 10),
            SubType = new string('操', OperationLogConsts.MaxSubTypeLength + 10),
            Action = "验证 Type/SubType 超长不再丢日志",
            Success = true,
        };

        await _writer.WriteAsync(entry);

        var expectedSubType = entry.SubType[..(OperationLogConsts.MaxSubTypeLength - 1)] + '…';
        var log = await FindSingleAsync(SubType: expectedSubType);
        log.ShouldNotBeNull();
        log.Type!.Length.ShouldBe(OperationLogConsts.MaxTypeLength);
        log.SubType!.Length.ShouldBe(OperationLogConsts.MaxSubTypeLength);
    }

    [Fact]
    public async Task Control_Characters_Are_Sanitized()
    {
        var entry = new OperationLogEntry
        {
            Type = "测试模块",
            SubType = "注入尝试",
            Action = "第一行\r\n伪造的第二行\t制表",
            Success = true,
        };

        await _writer.WriteAsync(entry);

        var log = await FindSingleAsync(SubType: "注入尝试");
        log.ShouldNotBeNull();
        log.Action!.ShouldBe("第一行 伪造的第二行 制表");
    }

    [Fact]
    public async Task CorrelationId_Is_Persisted_And_Truncated()
    {
        await _writer.WriteAsync(new OperationLogEntry
        {
            Type = "测试模块",
            SubType = "关联ID-正常",
            Success = true,
            CorrelationId = "32bit-n-guid",
        });
        await _writer.WriteAsync(new OperationLogEntry
        {
            Type = "测试模块",
            SubType = "关联ID-超长",
            Success = true,
            CorrelationId = new string('c', OperationLogConsts.MaxCorrelationIdLength + 100),
        });

        var normal = await FindSingleAsync(SubType: "关联ID-正常");
        normal.ShouldNotBeNull();
        normal.CorrelationId.ShouldBe("32bit-n-guid");

        var overlong = await FindSingleAsync(SubType: "关联ID-超长");
        overlong.ShouldNotBeNull();
        overlong.CorrelationId!.Length.ShouldBe(OperationLogConsts.MaxCorrelationIdLength);
        overlong.CorrelationId!.EndsWith('…').ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Success_Requires_Commit(bool commit)
    {
        var committer = GetRequiredService<OperationLogCommitter>();
        var subType = Guid.NewGuid().ToString("N");
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true))
        {
            await committer.WriteAsync(new OperationLogEntry
            {
                Type = "测试模块",
                SubType = subType,
                Success = true,
            });
            await uow.SaveChangesAsync();
            (await _repository.AnyAsync(x => x.SubType == subType)).ShouldBeFalse();
            if (commit)
            {
                await uow.CompleteAsync();
            }
            else
            {
                await uow.RollbackAsync();
            }
        }

        var logs = await WithUnitOfWorkAsync(() => _repository.GetListAsync(x => x.SubType == subType));
        logs.Count.ShouldBe(commit ? 1 : 0);
    }

    [Fact]
    public async Task Failure_Survives_Disconnect_And_Business_Rollback()
    {
        var committer = GetRequiredService<OperationLogCommitter>();
        var cancellation = GetRequiredService<ICancellationTokenProvider>();
        using (var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true))
        {
            using (cancellation.Use(new CancellationToken(canceled: true)))
            {
                await committer.WriteAsync(new OperationLogEntry
                {
                    Type = "测试模块",
                    SubType = "回滚后保留",
                    Success = false,
                    ErrorMessage = "业务失败",
                });
                cancellation.Token.IsCancellationRequested.ShouldBeTrue();
            }
            await uow.RollbackAsync();
        }

        var log = await FindSingleAsync(SubType: "回滚后保留");
        log.ShouldNotBeNull();
        log.Success.ShouldBeFalse();
        log.ErrorMessage.ShouldBe("业务失败");
    }

    private async Task<OperationLog?> FindSingleAsync(string? SubType = null)
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            var logs = await _repository.GetListAsync(x => x.SubType == SubType);
            return logs.Count == 0 ? null : logs[0];
        });
    }
}
