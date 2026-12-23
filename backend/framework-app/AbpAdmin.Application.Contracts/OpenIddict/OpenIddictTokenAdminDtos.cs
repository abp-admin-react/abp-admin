using System;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.OpenIddict;

/// <summary>宿主专用的令牌和授权管理。吊销后刷新令牌和引用令牌失效，自包含访问令牌仍可能有效至到期。</summary>
public interface IOpenIddictTokenAdminAppService : IApplicationService
{
    Task<PagedResultDto<OpenIddictAuthorizationDto>> QueryAuthorizationsAsync(GridQueryInput input);

    Task<PagedResultDto<OpenIddictTokenDto>> QueryTokensAsync(GridQueryInput input);

    Task<PagedResultDto<OpenIddictTokenDto>> GetTokensAsync(OpenIddictTokenListInput input);

    Task<PagedResultDto<OpenIddictAuthorizationDto>> GetAuthorizationsAsync(OpenIddictAuthorizationListInput input);

    /// <summary>吊销单个令牌（状态置 revoked）。</summary>
    Task RevokeTokenAsync(Guid id);

    /// <summary>吊销单个授权，并连带吊销其下全部令牌。</summary>
    Task RevokeAuthorizationAsync(Guid id);

    /// <summary>吊销某用户的全部令牌（等效强制该用户在所有应用重新登录）。</summary>
    Task<int> RevokeBySubjectAsync(string subject);

    /// <summary>手动清理过期令牌与授权，返回清理数量。</summary>
    Task<OpenIddictPruneResultDto> PruneAsync();
}

/// <summary>令牌分页查询，按创建时间倒序返回。</summary>
public class OpenIddictTokenListInput : PagedResultRequestDto
{
    /// <summary>用户 Id（subject）。</summary>
    public string? Subject { get; set; }

    /// <summary>应用 Id。</summary>
    public Guid? ApplicationId { get; set; }

    /// <summary>令牌类型：access_token / refresh_token / ...；空=全部。</summary>
    public string? Type { get; set; }

    /// <summary>状态：valid / revoked / redeemed / expired；空=全部。</summary>
    public string? Status { get; set; }
}

/// <summary>授权列表输入。同上：固定按创建时间倒序，不暴露 Sorting。</summary>
public class OpenIddictAuthorizationListInput : PagedResultRequestDto
{
    public string? Subject { get; set; }

    public Guid? ApplicationId { get; set; }

    public string? Status { get; set; }
}

public class OpenIddictTokenDto : EntityDto<Guid>
{
    public Guid? ApplicationId { get; set; }

    /// <summary>应用 ClientId（冗余便于展示）。</summary>
    public string? ApplicationClientId { get; set; }

    public Guid? AuthorizationId { get; set; }

    public string? Subject { get; set; }

    /// <summary>可见的本地账户名称。原始 subject 用于精确筛选、复制和吊销。</summary>
    public string? UserDisplayName { get; set; }

    public string? ReferenceId { get; set; }

    public string? Status { get; set; }

    public string? Type { get; set; }

    public DateTime? CreationDate { get; set; }

    public DateTime? ExpirationDate { get; set; }

    public DateTime? RedemptionDate { get; set; }
}

public class OpenIddictAuthorizationDto : EntityDto<Guid>
{
    public Guid? ApplicationId { get; set; }

    public string? ApplicationClientId { get; set; }

    public string? Subject { get; set; }

    public string? UserDisplayName { get; set; }

    public string? Status { get; set; }

    public string? Type { get; set; }

    /// <summary>授权的 scopes，逗号分隔。</summary>
    public string? Scopes { get; set; }

    public DateTime? CreationDate { get; set; }
}

public class OpenIddictPruneResultDto
{
    public long PrunedTokens { get; set; }

    public long PrunedAuthorizations { get; set; }
}
