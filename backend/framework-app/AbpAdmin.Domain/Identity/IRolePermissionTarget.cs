using System;
using System.Threading.Tasks;

namespace AbpAdmin.Identity;

public interface IRolePermissionTarget
{
    Task<LockedPermissionRole> LockAsync(Guid id, string expectedRoleName, bool forUpdate);
    Task<LockedPermissionRole?> LockForDeletionAsync(Guid id);
}

public sealed record LockedPermissionRole(string Name, bool IsDefault);

/// <summary>防止同一用户的授权差量交错提交，写入前核对目标仍然属于当前租户。</summary>
public interface IDirectUserPermissionTarget
{
    Task LockAsync(Guid id);
}
