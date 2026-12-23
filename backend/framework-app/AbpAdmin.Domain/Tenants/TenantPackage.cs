using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.Guids;

namespace AbpAdmin.Tenants;

public class TenantPackageMenu : Entity<Guid>
{
    public virtual Guid PackageId { get; protected set; }

    public virtual Guid TemplateMenuId { get; protected set; }

    protected TenantPackageMenu()
    {
    }

    public TenantPackageMenu(Guid id, Guid packageId, Guid templateMenuId)
        : base(id)
    {
        PackageId = packageId;
        TemplateMenuId = templateMenuId;
    }
}

public class TenantPackage : FullAuditedAggregateRoot<Guid>
{
    public virtual string Name { get; protected set; } = default!;

    public virtual string? Remark { get; set; }

    public virtual IReadOnlyList<TenantPackageMenu> Menus => _menus;

    private readonly List<TenantPackageMenu> _menus = new();

    protected TenantPackage()
    {
    }

    public TenantPackage(Guid id, string name, string? remark = null)
        : base(id)
    {
        Name = Check.NotNullOrWhiteSpace(name, nameof(name), TenantPackageConsts.MaxNameLength);
        Remark = remark;
    }

    public virtual void SetName(string name)
    {
        Name = Check.NotNullOrWhiteSpace(name, nameof(name), TenantPackageConsts.MaxNameLength);
    }

    public virtual void SetMenus(IEnumerable<Guid> templateMenuIds, IGuidGenerator guidGenerator)
    {
        Check.NotNull(guidGenerator, nameof(guidGenerator));

        _menus.RemoveAll(x => true);
        foreach (var menuId in templateMenuIds.Distinct())
        {
            _menus.Add(new TenantPackageMenu(guidGenerator.Create(), Id, menuId));
        }
    }
}
