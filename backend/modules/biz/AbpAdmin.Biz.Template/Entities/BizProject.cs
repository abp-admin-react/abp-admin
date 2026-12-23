using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace AbpAdmin.Biz.Template.Entities;

/// <summary>模块各自管理迁移。跨上下文外键会让迁移顺序互相依赖，关联应使用标识并由应用层组合。</summary>
public class BizProject : AuditedAggregateRoot<Guid>
{
    public string Name { get; protected set; } = default!;

    public string? Description { get; protected set; }

    public bool IsActive { get; protected set; }

    protected BizProject()
    {
    }

    public BizProject(Guid id, string name, string? description = null, bool isActive = true)
        : base(id)
    {
        Name = name;
        Description = description;
        IsActive = isActive;
    }

    public void SetName(string name)
    {
        Name = name;
    }

    public void SetDescription(string? description)
    {
        Description = description;
    }

    public void SetIsActive(bool isActive)
    {
        IsActive = isActive;
    }
}
