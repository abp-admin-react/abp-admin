using System;
using System.Threading.Tasks;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;

namespace AbpAdmin.Identity;

public sealed class EfCoreMemberLock(IDbContextProvider<AbpAdminDbContext> provider,
    ICurrentTenant tenant, ICancellationTokenProvider cancellation) : IMemberLock, ITransientDependency
{
    public async Task AcquireAsync(Guid id)
    {
        var db = await provider.GetDbContextAsync();
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("Member changes require an active transaction.");
        var tenantId = tenant.Id;
        var rows = await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "AppMembers"
            WHERE "Id" = {id} AND "TenantId" IS NOT DISTINCT FROM {tenantId} FOR UPDATE
            """).ToListAsync(cancellation.Token);
        if (rows.Count != 1) throw new EntityNotFoundException(typeof(MemberAccount), id);
    }
}
