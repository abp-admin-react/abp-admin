using System;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Identity;

public interface IIdentitySessionAppService : IApplicationService
{
    Task<PagedResultDto<IdentitySessionDto>> QueryAsync(GridQueryInput input);

    Task<PagedResultDto<IdentitySessionDto>> GetListAsync(GetIdentitySessionListInput input);

    Task RevokeAsync(Guid id);

    /// <summary>
    /// 吊销指定用户的全部会话（强制该用户全端下线）。
    /// </summary>
    Task RevokeAllByUserAsync(Guid userId);
}

public class GetIdentitySessionListInput : PagedAndSortedResultRequestDto
{
    public Guid? UserId { get; set; }

    public string? Device { get; set; }

    public string? ClientId { get; set; }
}

public class IdentitySessionDto : EntityDto<Guid>
{
    public string SessionId { get; set; } = default!;

    public Guid UserId { get; set; }

    /// <summary>昵称优先，其次是非邮箱登录名。无可用名称时为空，吊销始终使用原 ID。</summary>
    public string? UserDisplayName { get; set; }

    public string? Device { get; set; }

    public string? DeviceInfo { get; set; }

    public string? ClientId { get; set; }

    public string? IpAddresses { get; set; }

    /// <summary>最近登录 IP 归属地，内网和回环地址标为内网 IP，无法解析时为空。</summary>
    public string? IpRegion { get; set; }

    public DateTime SignedIn { get; set; }

    public DateTime? LastAccessed { get; set; }
}
