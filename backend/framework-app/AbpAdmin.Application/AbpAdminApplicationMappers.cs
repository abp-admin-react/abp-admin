using System;
using System.Collections.Generic;
using System.Linq;
using AbpAdmin.DataScopes;
using AbpAdmin.Localization;
using AbpAdmin.Menus;
using Riok.Mapperly.Abstractions;
using Volo.Abp.Mapperly;

namespace AbpAdmin;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class LanguageMappers : MapperBase<Language, LanguageDto>
{
    public override partial LanguageDto Map(Language source);

    public override partial void Map(Language source, LanguageDto destination);
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class MenuMappers : MapperBase<Menu, MenuDto>
{
    public override partial MenuDto Map(Menu source);

    public override partial void Map(Menu source, MenuDto destination);
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class RoleDataScopeMappers : MapperBase<RoleDataScope, RoleDataScopeDto>
{
    [MapProperty(nameof(RoleDataScope.CustomOrganizationUnits), nameof(RoleDataScopeDto.CustomOrganizationUnitIds))]
    public override partial RoleDataScopeDto Map(RoleDataScope source);

    [MapProperty(nameof(RoleDataScope.CustomOrganizationUnits), nameof(RoleDataScopeDto.CustomOrganizationUnitIds))]
    public override partial void Map(RoleDataScope source, RoleDataScopeDto destination);

    private List<Guid> ToOrganizationUnitIds(ICollection<RoleDataScopeOrganizationUnit> source)
        => source.Select(x => x.OrganizationUnitId).ToList();
}
