using System;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Tenants;

public sealed class CreateTenantWithOptionsDto : TenantCreateDto
{
    public Guid? EditionId { get; set; }
    public Guid? PackageId { get; set; }
}
