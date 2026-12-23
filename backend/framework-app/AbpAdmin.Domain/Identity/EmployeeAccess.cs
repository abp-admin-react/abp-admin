using System;
using System.Threading.Tasks;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Identity;

/// <summary>员工准入按 ABP 用户 ID 显式登记。无记录的历史账号尚未核实，不可登录后台。</summary>
public class EmployeeAccess : Entity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public bool IsEnabled { get; private set; }
    public bool IsBuiltIn { get; private set; }
    [DisableAuditing]
    public Guid SessionVersion { get; private set; }
    public Guid? MemberId { get; private set; }

    private EmployeeAccess() { }

    internal EmployeeAccess(Guid userId, Guid? tenantId, bool builtIn = false) : base(userId)
    {
        TenantId = tenantId;
        IsBuiltIn = builtIn;
        IsEnabled = true;
        SessionVersion = Guid.NewGuid();
    }

    public void ChangeAdmission(bool enabled)
    {
        if (IsBuiltIn) throw new InvalidOperationException("内置管理员的后台准入由系统维护。");
        if (IsEnabled == enabled) return;
        IsEnabled = enabled;
        SessionVersion = Guid.NewGuid();
    }

    public void Link(MemberAccount member)
    {
        if (!IsEnabled || MemberId != null || !member.IsEnabled || member.TenantId != TenantId)
            throw new InvalidOperationException("员工与会员不符合关联条件。");
        MemberId = member.Id;
    }

    public void Unlink() => MemberId = null;
}

public interface IMemberLock
{
    Task AcquireAsync(Guid id);
}

/// <summary>会员资料。登录凭据由会员服务保管，管理端不映射会员密码或会话。</summary>
public class MemberAccount : Entity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public string Email { get; private set; } = null!;
    public string NormalizedEmail { get; private set; } = null!;
    public string Nickname { get; private set; } = null!;
    public bool IsEnabled { get; private set; }
    public DateTime CreationTime { get; private set; }
    public Guid Version { get; private set; }

    private MemberAccount() { }

    public void ChangeStatus(bool enabled)
    {
        if (IsEnabled == enabled) return;
        IsEnabled = enabled;
        Version = Guid.NewGuid();
    }
}

/// <summary>会员端签发，员工本人在管理端一次性消费。管理端不返回摘要或原始关联码。</summary>
public class MemberLinkChallenge : Entity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    [DisableAuditing]
    public string Digest { get; private set; } = null!;
    public Guid MemberVersion { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    private MemberLinkChallenge() { }
}
