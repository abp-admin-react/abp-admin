using System.ComponentModel.DataAnnotations;
using AbpAdmin.Identity;
using Volo.Abp.Account;
using Volo.Abp.ObjectExtending;
using Volo.Abp.Threading;

namespace AbpAdmin;

public static class AbpAdminDtoExtensions
{
    private static readonly OneTimeRunner OneTimeRunner = new OneTimeRunner();

    public static void Configure()
    {
        OneTimeRunner.Run(() =>
        {
            ObjectExtensionManager.Instance
                .AddOrUpdate<RegisterDto>(registration => registration.Validators.Add(context =>
                {
                    var input = (RegisterDto)context.ValidatingObject;
                    // 公开注册只比较本次输入，在任何账号查询之前返回普通模型校验错误。
                    if (UserNickname.IsMismatchedEmailLogin(input.UserName, input.EmailAddress))
                        context.ValidationErrors.Add(new ValidationResult(
                            "An email address used as a login name must match the registration email.", [nameof(RegisterDto.UserName)]));
                }))
                .AddOrUpdateProperty<RegisterDto, string>(UserNickname.PropertyName,
                    property => property.Attributes.Add(new OptionalNicknameAttribute()))
                .AddOrUpdateProperty<ProfileDto, string>(UserNickname.PropertyName)
                .AddOrUpdateProperty<UpdateProfileDto, string>(UserNickname.PropertyName);
        });
    }
}
