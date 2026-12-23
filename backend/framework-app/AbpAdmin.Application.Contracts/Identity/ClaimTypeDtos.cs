using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

public interface IClaimTypeAppService : IApplicationService
{
    Task<PagedResultDto<ClaimTypeDto>> QueryAsync(GridQueryInput input);

    Task<PagedResultDto<ClaimTypeDto>> GetListAsync(PagedAndSortedResultRequestDto input);

    Task<List<ClaimTypeDto>> GetLookupAsync();

    Task<ClaimTypeDto> CreateAsync(CreateClaimTypeDto input);

    Task<ClaimTypeDto> UpdateAsync(Guid id, UpdateClaimTypeDto input);

    Task DeleteAsync(Guid id);
}

public class ClaimTypeDto : EntityDto<Guid>
{
    public string Name { get; set; } = default!;

    public bool Required { get; set; }

    public bool IsStatic { get; set; }

    public string? Regex { get; set; }

    public string? RegexDescription { get; set; }

    public string? Description { get; set; }

    public IdentityClaimValueType ValueType { get; set; }
}

public class CreateClaimTypeDto
{
    [Required]
    [StringLength(128)]
    public string Name { get; set; } = default!;

    public bool Required { get; set; }

    public string? Regex { get; set; }

    public string? RegexDescription { get; set; }

    public string? Description { get; set; }

    [EnumDataType(typeof(IdentityClaimValueType), ErrorMessage = "未知的值类型。")]
    public IdentityClaimValueType ValueType { get; set; }
}

public class UpdateClaimTypeDto : CreateClaimTypeDto
{
}

public class ClaimValueDto
{
    public string ClaimType { get; set; } = default!;

    public string ClaimValue { get; set; } = default!;
}

public interface IIdentityClaimAppService : IApplicationService
{
    Task<List<ClaimValueDto>> GetUserClaimsAsync(Guid userId);

    Task UpdateUserClaimsAsync(Guid userId, List<ClaimValueDto> claims);

    Task<List<ClaimValueDto>> GetRoleClaimsAsync(Guid roleId);

    Task UpdateRoleClaimsAsync(Guid roleId, List<ClaimValueDto> claims);
}
