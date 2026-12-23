using System;
using System.Threading.Tasks;
using AbpAdmin.DataScopes;
using AbpAdmin.Grids;
using Volo.Abp.BackgroundJobs;

namespace AbpAdmin.Identity;

[BackgroundJobName("abpadmin.user-export")]
public class UserExportJobArgs
{
    public Guid? TenantId { get; set; }

    public Guid UserId { get; set; }

    public string? Filter { get; set; }

    public GridQueryInput? GridQuery { get; set; }

    /// <summary>冻结状态按发起导出的时刻计算，使计数与后台作业使用相同的时间边界。</summary>
    public DateTimeOffset StatusAsOf { get; set; }

    public bool MaskSensitive { get; set; } = true;
    public bool IncludeSecurity { get; set; }
    public string? AccessDigest { get; set; }

    public static async Task<string> GetAccessDigestAsync(ICurrentDataScopeProvider scopes) =>
        EmployeeDirectory.ScopeVersion(await scopes.GetEmployeeScopesAsync(),
            EmployeeDirectoryPermissions.Query, EmployeeDirectoryPermissions.ViewContact,
            EmployeeDirectoryPermissions.ViewSecurity, EmployeeDirectoryPermissions.Export);
}
