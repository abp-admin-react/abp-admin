using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace AbpAdmin.Localization;

public interface ILanguageTextRepository : IRepository<LanguageText, Guid>
{
    Task<LanguageText?> FindAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName,
        string name,
        CancellationToken cancellationToken = default);

    Task<List<LanguageText>> GetListAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName,
        string name,
        CancellationToken cancellationToken = default);
}
