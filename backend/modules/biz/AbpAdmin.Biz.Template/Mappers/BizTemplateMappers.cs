using AbpAdmin.Biz.Template.Entities;
using AbpAdmin.Biz.Template.Services.Dtos;
using Riok.Mapperly.Abstractions;
using Volo.Abp.Mapperly;

namespace AbpAdmin.Biz.Template.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class BizProjectToDtoMapper : MapperBase<BizProject, BizProjectDto>
{
    public override partial BizProjectDto Map(BizProject source);

    public override partial void Map(BizProject source, BizProjectDto destination);
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class BizDataScopeDemoToDtoMapper : MapperBase<BizDataScopeDemo, BizDataScopeDemoDto>
{
    public override partial BizDataScopeDemoDto Map(BizDataScopeDemo source);

    public override partial void Map(BizDataScopeDemo source, BizDataScopeDemoDto destination);
}
