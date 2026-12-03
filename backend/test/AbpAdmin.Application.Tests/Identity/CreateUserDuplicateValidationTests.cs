using System.ComponentModel.DataAnnotations;
using System.Linq;
using AbpAdmin.ClientErrors;
using AbpAdmin.Domain.ClientErrors;
using Microsoft.AspNetCore.Identity;
using Shouldly;
using Volo.Abp.Account;
using Xunit;

namespace AbpAdmin.Identity;

public class CreateUserDuplicateValidationTests
{
    [Theory]
    [InlineData("unrelated@example.test", true)]
    [InlineData("USER@EXAMPLE.TEST", false)]
    [InlineData("ordinary-login", false)]
    public void Anonymous_registration_validates_login_format_using_only_submitted_values(string login, bool invalid)
    {
        AbpAdminDtoExtensions.Configure();
        var input = new RegisterDto { UserName = login, EmailAddress = "user@example.test" };
        var errors = input.Validate(new ValidationContext(input));
        errors.SelectMany(error => error.MemberNames).Contains(nameof(input.UserName)).ShouldBe(invalid);
    }

    [Theory]
    [InlineData("DuplicateUserName", "userName")]
    [InlineData("DuplicateEmail", "email")]
    [InlineData("DuplicateEmail,DuplicateUserName", "userName,email")]
    [InlineData("DuplicateEmail,DuplicateEmail", "email")]
    [InlineData("InvalidEmail,DuplicateEmail", "email")]
    [InlineData("InvalidEmail,DuplicateEmail," + AbpAdminDomainErrorCodes.Identity.InvalidNickname, "nickname,email")]
    [InlineData("InvalidUserName," + AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch, "userName")]
    [InlineData("InvalidUserName,InvalidEmail,DuplicateEmail," + AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch, "userName,email")]
    [InlineData(AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch, "userName")]
    [InlineData(AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch + ",DuplicateEmail", "userName,email")]
    [InlineData("DuplicateUserName," + AbpAdminDomainErrorCodes.Identity.InvalidNickname, "userName,nickname")]
    [InlineData("DuplicateEmail,DuplicateUserName," + AbpAdminDomainErrorCodes.Identity.InvalidNickname, "userName,nickname,email")]
    [InlineData(AbpAdminDomainErrorCodes.Identity.InvalidNickname + "," + AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch, "userName,nickname")]
    [InlineData("DuplicateEmail,DuplicateUserName," + AbpAdminDomainErrorCodes.Identity.InvalidNickname + "," + AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch, "userName,nickname,email")]
    public void Known_errors_project_only_the_reported_fields(string codes, string fields)
    {
        const string submittedValue = "private-value@example.test";
        var result = IdentityResult.Failed(codes.Split(',')
            .Select(code => new IdentityError { Code = code, Description = submittedValue }).ToArray());
        var internalCode = AbpAdminIdentityUserAppService.GetUserValidationErrorCode(result);
        var catalog = new PublicErrorCatalog([new PublicErrorDefinitionRegistry()]);
        var projection = new ClientErrorProjectionCore(catalog).Project(new PublicErrorProjectionInput
        {
            InternalCode = internalCode,
        });

        projection.PublicCode.ShouldBe(ClientErrorCodes.ValidationFailed);
        projection.Kind.ShouldBe(PublicErrorKind.Validation);
        projection.ValidationErrors.Select(error => error.Members.Single()).ShouldBe(fields.Split(','));
        projection.ValidationErrors.ShouldAllBe(error => !error.Message.Contains(submittedValue));
        projection.Data.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("InvalidEmail")]
    [InlineData("InvalidUserName")]
    [InlineData("InvalidEmail,DuplicateUserName")]
    [InlineData("InvalidUserName,DuplicateEmail")]
    [InlineData("DuplicateUserName,CustomStoreFailure")]
    [InlineData("CustomStoreFailure,DuplicateEmail")]
    [InlineData("duplicateemail")]
    [InlineData("")]
    public void Other_identity_failures_keep_the_original_error_handling(string codes)
    {
        var result = IdentityResult.Failed(codes.Split(',', System.StringSplitOptions.RemoveEmptyEntries)
            .Select(code => new IdentityError { Code = code, Description = "DuplicateUserName" }).ToArray());

        AbpAdminIdentityUserAppService.GetUserValidationErrorCode(result).ShouldBeNull();
    }
}
