using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Entities;

namespace AbpAdmin.Biz.Template.Services;

public interface IBizProjectAccessService
{
    /// <summary>管理端用 EntityNotFoundException 报告缺失。客户端若复用此查询会泄露项目是否存在。</summary>
    Task<BizProject> GetRequiredAsync(Guid id);

    Task<BizProject> GetOwnedActiveAsync(Guid id, Guid ownerUserId);

    Task<List<BizProject>> GetOwnedListAsync(Guid ownerUserId);
}
