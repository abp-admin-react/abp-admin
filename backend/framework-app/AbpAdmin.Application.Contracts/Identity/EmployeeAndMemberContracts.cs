using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;

namespace AbpAdmin.Identity;

public interface IEmployeeAccessAppService : IApplicationService
{
    Task UpdateAsync(Guid id, ChangeEmployeeAccessInput input);
}

public sealed class ChangeEmployeeAccessInput
{
    [Required] public bool? Enabled { get; set; }
    /// <summary>只有尚未登记的历史员工使用 null。</summary>
    public Guid? ExpectedVersion { get; set; }
}

public interface IMemberDirectoryAppService : IApplicationService
{
    Task<PagedResultDto<MemberRowDto>> QueryAsync(GridQueryInput input);
    Task UpdateStatusAsync(Guid id, ChangeMemberStatusInput input);
    Task UnlinkAsync(Guid id, UnlinkMemberInput input);
}

public sealed class MemberRowDto : EntityDto<Guid>
{
    public string Nickname { get; set; } = null!;
    public string MaskedEmail { get; set; } = null!;
    public bool IsEnabled { get; set; }
    public DateTime CreationTime { get; set; }
    public Guid Version { get; set; }
    public bool IsLinked { get; set; }
    /// <summary>仅返回当前操作者可见的关联员工 ID。</summary>
    public Guid? EmployeeId { get; set; }
    public string? EmployeeDisplayName { get; set; }
}

public sealed class ChangeMemberStatusInput
{
    [Required] public bool? Enabled { get; set; }
    [Required] public Guid? ExpectedVersion { get; set; }
}

public sealed class UnlinkMemberInput
{
    [Required] public Guid? EmployeeId { get; set; }
    [Required] public Guid? ExpectedVersion { get; set; }
}

public interface IMyMembershipAppService : IApplicationService
{
    Task<MyMembershipDto> GetAsync();
    Task ConnectAsync(ConnectMemberInput input);
}

public sealed class MyMembershipDto
{
    public Guid? MemberId { get; set; }
}

public sealed class ConnectMemberInput
{
    [Required, StringLength(32, MinimumLength = 32), DisableAuditing]
    public string Code { get; set; } = null!;
}
