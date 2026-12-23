using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.Localization;

public class EfCoreLanguageTextRepository : EfCoreRepository<AbpAdminDbContext, LanguageText, Guid>, ILanguageTextRepository
{
    public EfCoreLanguageTextRepository(IDbContextProvider<AbpAdminDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    private static IQueryable<LanguageText> ForResource(
        DbSet<LanguageText> texts, Guid? tenantId, string resourceName, string cultureName) =>
        texts.Where(x => x.TenantId == tenantId && x.ResourceName == resourceName && x.CultureName == cultureName);

    public virtual async Task<LanguageText?> FindAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName,
        string name,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await ForResource(dbSet, tenantId, resourceName, cultureName)
            .FirstOrDefaultAsync(x => x.Name == name, cancellationToken);
    }

    public virtual async Task<List<LanguageText>> GetListAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await ForResource(dbSet, tenantId, resourceName, cultureName)
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public virtual async Task DeleteAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName,
        string name,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        var entity = await ForResource(dbSet, tenantId, resourceName, cultureName)
            .FirstOrDefaultAsync(x => x.Name == name, cancellationToken);

        if (entity != null)
        {
            dbSet.Remove(entity);
        }
    }
}
