using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AbpAdmin.EntityFrameworkCore;

internal static class TransactionLockExtensions
{
    // 外部约束：PostgreSQL 在事务结束时释放锁。修改风险：缺少外层事务会让锁在下一条业务语句前失效。
    internal static Task AcquireAdvisoryLockAsync(
        this DatabaseFacade database, string key, string missingTransactionMessage, CancellationToken cancellationToken)
    {
        if (database.CurrentTransaction == null)
            throw new InvalidOperationException(missingTransactionMessage);

        return database.ExecuteSqlAsync(
            $"SELECT pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtextextended({key}, 0))", cancellationToken);
    }
}
