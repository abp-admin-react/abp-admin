using AbpAdmin.DataDictionaries;
using EasyAbp.Abp.DataDictionary;

namespace AbpAdmin.Identity;

/// <summary>
/// 用户导出结果。
/// 同步导出时直接返回文件流（走 Controller），异步导出时返回 Queued 状态。
/// </summary>
public class UserExportResultDto
{
    public bool IsQueued { get; set; }

    public string? Message { get; set; }

    public static UserExportResultDto Queued() => new()
    {
        IsQueued = true,
        Message = "导出任务已排队，完成后将通过邮件通知您。"
    };
}

public static class UserExportBooleanTexts
{
    public const string Yes = "是";
    public const string No = "否";
}

public static class UserExportColumnNames
{
    public const string Nickname = "昵称";
    public const string UserName = "用户名";
    public const string Name = "名";
    public const string Surname = "姓";
    public const string Email = "邮箱";
    public const string EmailConfirmed = "邮箱已确认";
    public const string PhoneNumber = "手机号";
    public const string PhoneNumberConfirmed = "手机号已确认";
    public const string IsActive = "是否启用";
    public const string LockoutEnd = "锁定截止时间";
    public const string RoleNames = "角色";
    public const string OrganizationUnits = "组织单元";
    public const string CreationTime = "创建时间";
    public const string LastPasswordChangeTime = "最后密码修改时间";
}

/// <summary>
/// 当前账户状态。
/// </summary>
public class AccountStatusDto
{
    public string? Nickname { get; set; }
    public bool ShouldChangePassword { get; set; }

    public string? Reason { get; set; }
}

public class UserExportRenderDto
{
    [DictionaryCodeField(AbpAdminDictionaryCodes.EnabledStatus)]
    public string? IsActiveCode { get; set; }

    [DictionaryRenderField(AbpAdminDictionaryCodes.EnabledStatus)]
    public string? IsActiveText { get; set; }
}
