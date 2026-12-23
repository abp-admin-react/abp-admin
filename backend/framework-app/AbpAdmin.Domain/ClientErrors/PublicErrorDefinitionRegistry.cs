using System;
using System.Collections.Generic;
using System.Linq;
using AbpAdmin.ClientErrors;
using AbpAdmin.Imaging;
using AbpAdmin.Modules;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Domain.ClientErrors;

[ExposeServices(typeof(IPublicErrorDefinitionProvider))]
public class PublicErrorDefinitionRegistry : IPublicErrorDefinitionProvider, ISingletonDependency
{
    private readonly List<PublicErrorDefinition> _definitions = new();

    public PublicErrorDefinitionRegistry()
    {
        RegisterBaseDefinitions();
    }

    public IReadOnlyList<PublicErrorDefinition> GetDefinitions() => _definitions.AsReadOnly();

    public void Register(PublicErrorDefinition definition)
    {
        if (string.IsNullOrEmpty(definition.InternalCode))
        {
            throw new ArgumentException("InternalCode is required.", nameof(definition));
        }

        if (string.IsNullOrEmpty(definition.PublicCode))
        {
            throw new ArgumentException("PublicCode is required.", nameof(definition));
        }

        if (_definitions.Any(d => d.InternalCode == definition.InternalCode))
        {
            throw new InvalidOperationException(
                $"Duplicate internal code: {definition.InternalCode}");
        }

        var existingPublic = _definitions.FirstOrDefault(d => d.PublicCode == definition.PublicCode);
        if (existingPublic != null
            && !PublicErrorCatalogStartupValidator.AreConsistent(existingPublic, definition))
        {
            throw new InvalidOperationException(
                $"Inconsistent public code '{definition.PublicCode}'.");
        }

        _definitions.Add(definition);
    }

    private void RegisterBaseDefinitions()
    {
        var retryAfter = new PublicErrorParameterDefinition
        {
            Name = ClientErrorFieldNames.RetryAfterSeconds,
            Source = PublicErrorParameterSource.RetryAfterSeconds,
            ValueType = PublicErrorParameterValueType.Int32,
            MinValue = 0,
            MaxValue = 86400,
            CanReturnToClient = true,
        };

        Register(Define("Client:ModuleDisabled", "ModuleDisabled", PublicErrorKind.Business) with
        {
            InternalCode = DeploymentModuleErrorCodes.Disabled,
            PublicHttpStatuses = [409],
        });
        Register(Define(ClientErrorCodes.AuthenticationRequired, "AuthenticationRequired", PublicErrorKind.Authentication));
        Register(Define(ClientErrorCodes.Forbidden, "Forbidden", PublicErrorKind.Forbidden));

        var validationFailed = Define(ClientErrorCodes.ValidationFailed, "ValidationFailed", PublicErrorKind.Validation);
        Register(validationFailed);
        Register(validationFailed with { InternalCode = AbpAdminDomainErrorCodes.Menus.MenuInvalidParent });
        Register(validationFailed with { InternalCode = AbpAdminDomainErrorCodes.Menus.MenuInvalidButtons });

        static PublicErrorValidationRule Field(string name, PublicValidationRuleKind kind, string messageKey) =>
            new() { PublicFieldName = name, RuleKind = kind, MessageKey = messageKey };

        var loginEmailMismatch = Field("userName", PublicValidationRuleKind.Format, "LoginEmailMismatch");
        var userNameTaken = Field("userName", PublicValidationRuleKind.Unique, "UserNameTaken");
        var emailTaken = Field("email", PublicValidationRuleKind.Unique, "EmailTaken");
        var invalidNickname = Field("nickname", PublicValidationRuleKind.Format, "InvalidNickname");

        void RegisterFields(string code, params PublicErrorValidationRule[] fields) =>
            Register(validationFailed with { InternalCode = code, ValidationRules = fields });

        RegisterFields(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageNotFound,
            Field("packageId", PublicValidationRuleKind.Range, "MenuPackageUnavailable"));
        RegisterFields(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageMenusEmpty,
            Field("packageId", PublicValidationRuleKind.Required, "MenuPackageEmpty"));
        RegisterFields(AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch, loginEmailMismatch);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.LoginEmailMismatchAndDuplicateEmail, loginEmailMismatch, emailTaken);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.InvalidNickname, invalidNickname);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndDuplicateEmail, invalidNickname, emailTaken);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.DuplicateUserName, userNameTaken);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.DuplicateEmail, emailTaken);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.DuplicateUserNameAndEmail, userNameTaken, emailTaken);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndDuplicateLogin, userNameTaken, invalidNickname);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndDuplicateLoginAndEmail, userNameTaken, invalidNickname, emailTaken);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndLoginEmailMismatch, loginEmailMismatch, invalidNickname);
        RegisterFields(AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndLoginEmailMismatchAndDuplicateEmail, loginEmailMismatch, invalidNickname, emailTaken);

        Register(Define(ClientErrorCodes.NotFound, "NotFound", PublicErrorKind.NotFound));
        var rateLimited = Define(ClientErrorCodes.RateLimited, "RateLimited", PublicErrorKind.RateLimited) with
        {
            AllowedParameters = [retryAfter],
        };
        Register(rateLimited);
        var conflict = Define(ClientErrorCodes.Conflict, "Conflict", PublicErrorKind.Conflict);
        Register(conflict);
        Register(conflict with { InternalCode = AbpAdminDomainErrorCodes.Identity.RoleHasUsers });
        Register(conflict with { InternalCode = AbpAdminDomainErrorCodes.Identity.RoleHasDepartments });
        Register(Define(ClientErrorCodes.OperationFailed, "OperationFailed", PublicErrorKind.Business));

        var unexpected = Define(ClientErrorCodes.Unexpected, "Unexpected", PublicErrorKind.Server) with
        {
            AllowedParameters =
            [
                retryAfter with
                {
                    Source = PublicErrorParameterSource.ExceptionData,
                    SourceKey = nameof(AbpAdminImageProcessingBusyException.RetryAfterSeconds),
                },
            ],
            PublicHttpStatuses = [500, 503],
        };
        Register(unexpected);
        Register(unexpected with { InternalCode = AbpAdminDomainErrorCodes.Imaging.ImageProcessingBusy });
        Register(rateLimited with { InternalCode = AbpAdminDomainErrorCodes.RateLimiting.OperationRateLimitExceeded });
        Register(rateLimited with { InternalCode = AbpAdminDomainErrorCodes.RateLimiting.OperationBanned });

        static PublicErrorParameterDefinition FileField(string name, int maxLength) => new()
        {
            Name = name,
            Source = PublicErrorParameterSource.ExceptionData,
            SourceKey = name,
            ValueType = PublicErrorParameterValueType.String,
            MaxLength = maxLength,
            CanReturnToClient = true,
        };

        Register(Define(AbpAdminDomainErrorCodes.Files.ContentMismatch, "FileContentMismatch", PublicErrorKind.Validation) with
        {
            AllowedParameters =
            [
                FileField(ManagementCompatibilityDataWhitelist.FileUploadRejection.FileName, 256),
                FileField(ManagementCompatibilityDataWhitelist.FileUploadRejection.Reason, 64),
            ],
        });
        Register(Define("AbpAdmin:Export:SyncThresholdExceeded", "SyncExportThresholdExceeded", PublicErrorKind.Business));

        Register(Define(AbpAdminIdentityClaimsErrorCodes.CannotCarryRole, "CannotCarryRole", PublicErrorKind.Forbidden));
        Register(Define(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation, "RoleDataScopeEscalation", PublicErrorKind.Forbidden));
        Register(Define(AbpAdminDomainErrorCodes.Identity.RolePermissionTargetChanged,
            "RolePermissionTargetChanged", PublicErrorKind.Conflict));
        Register(Define(AbpAdminDomainErrorCodes.Identity.RolePermissionNameAmbiguous,
            "RolePermissionNameAmbiguous", PublicErrorKind.Conflict));
        Register(Define(AbpAdminDomainErrorCodes.Identity.RolePermissionIdRequired,
            "RolePermissionIdRequired", PublicErrorKind.Validation));
    }

    private static PublicErrorDefinition Define(string code, string messageKey, PublicErrorKind kind) => new()
    {
        InternalCode = code,
        PublicCode = code,
        ResourceType = typeof(ClientErrorResource),
        MessageKey = messageKey,
        Kind = kind,
    };

    IEnumerable<PublicErrorDefinition> IPublicErrorDefinitionProvider.GetDefinitions()
    {
        return GetDefinitions();
    }
}
