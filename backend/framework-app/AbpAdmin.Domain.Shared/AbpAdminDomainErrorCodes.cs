namespace AbpAdmin;

public static class AbpAdminDomainErrorCodes
{
    public const string HostSideOnly = "AbpAdmin:HostSideOnly";

    public static class Menus
    {
        public const string MenuNotFound = "AbpAdmin:MenuNotFound";

        public const string MenuDuplicatePath = "AbpAdmin:MenuDuplicatePath";

        public const string MenuHasChildren = "AbpAdmin:MenuHasChildren";

        public const string MenuParentCycle = "AbpAdmin:MenuParentCycle";

        public const string MenuTypeMismatch = "AbpAdmin:MenuTypeMismatch";

        public const string HostTemplateMissing = "AbpAdmin:MenuHostTemplateMissing";

        public const string PackageMenusDangling = "AbpAdmin:MenuPackageMenusDangling";

        public const string MenuInvalidPath = "AbpAdmin:MenuInvalidPath";

        public const string MenuInvalidPermission = "AbpAdmin:MenuInvalidPermission";

        public const string MenuInvalidParent = "AbpAdmin:MenuInvalidParent";
        public const string MenuInvalidButtons = "AbpAdmin:MenuInvalidButtons";
    }

    public static class TenantPackages
    {
        public const string TenantPackageNotFound = "AbpAdmin:TenantPackageNotFound";

        public const string TenantPackageNameDuplicate = "AbpAdmin:TenantPackageNameDuplicate";

        public const string InvalidTemplateMenu = "AbpAdmin:TenantPackageInvalidTemplateMenu";

        public const string TenantPackageMenusEmpty = "AbpAdmin:TenantPackageMenusEmpty";
    }

    public static class Localization
    {
        public const string LanguageAlreadyExists = "AbpAdmin:LanguageAlreadyExists";
        public const string CannotDeleteDefaultLanguage = "AbpAdmin:CannotDeleteDefaultLanguage";
        public const string CannotDisableDefaultLanguage = "AbpAdmin:CannotDisableDefaultLanguage";
        public const string CannotSetDisabledLanguageAsDefault = "AbpAdmin:CannotSetDisabledLanguageAsDefault";
        public const string CannotModifyCultureName = "AbpAdmin:CannotModifyCultureName";

        public const string UnknownResourceName = "AbpAdmin:UnknownLocalizationResource";

        public const string InvalidCultureName = "AbpAdmin:InvalidLocalizationCultureName";

        public const string ClientErrorResourceReadOnly = "AbpAdmin:ClientErrorResourceReadOnly";
    }

    public static class Tenants
    {
        public const string TenantIsPassive = "AbpAdmin:TenantIsPassive";

        public const string TenantActivationExpired = "AbpAdmin:TenantActivationExpired";

        public const string TenantConnectionStringManagementDisabled = "AbpAdmin:TenantConnectionStringManagementDisabled";

        public const string InvalidTenantConnectionStringName = "AbpAdmin:InvalidTenantConnectionStringName";

        public const string InvalidTenantConnectionStringValue = "AbpAdmin:InvalidTenantConnectionStringValue";

        public const string TenantMenuCleanupWrongTenantContext = "AbpAdmin:TenantMenuCleanupWrongTenantContext";
    }

    public static class Editions
    {
        public const string CannotMoveTenantsToSameEdition = "AbpAdmin:CannotMoveTenantsToSameEdition";
    }

    public static class DataScopes
    {
        public const string RoleDataScopeNotFound = "AbpAdmin:DataScope:RoleDataScopeNotFound";

        public const string RoleDataScopeAlreadyExists = "AbpAdmin:DataScope:RoleDataScopeAlreadyExists";

        public const string RoleDataScopeRoleNotFound = "AbpAdmin:DataScope:RoleDataScopeRoleNotFound";

        public const string RoleDataScopeOrganizationUnitNotFound = "AbpAdmin:DataScope:RoleDataScopeOrganizationUnitNotFound";

        public const string CannotResolveOrganizationUnit = "AbpAdmin:DataScope:CannotResolveOrganizationUnit";

        public const string RoleDataScopeEscalation = "AbpAdmin:DataScope:RoleDataScopeEscalation";

        public const string RoleDataScopeCustomOuOutOfScope = "AbpAdmin:DataScope:RoleDataScopeCustomOuOutOfScope";
    }

    public static class Identity
    {
        public const string RoleHasUsers = "AbpAdmin:Identity:RoleHasUsers";
        public const string RoleHasDepartments = "AbpAdmin:Identity:RoleHasDepartments";
        public const string RolePermissionTargetChanged = "AbpAdmin:RolePermissionTargetChanged";
        public const string RolePermissionNameAmbiguous = "AbpAdmin:RolePermissionNameAmbiguous";
        public const string RolePermissionIdRequired = "AbpAdmin:RolePermissionIdRequired";
        public const string DuplicateUserName = "AbpAdmin:Identity:DuplicateUserName";
        public const string DuplicateEmail = "AbpAdmin:Identity:DuplicateEmail";
        public const string DuplicateUserNameAndEmail = "AbpAdmin:Identity:DuplicateUserNameAndEmail";
        public const string InvalidNickname = "AbpAdmin:Identity:InvalidNickname";
        public const string InvalidNicknameAndDuplicateEmail = "AbpAdmin:Identity:InvalidNicknameAndDuplicateEmail";
        public const string LoginEmailMismatch = "AbpAdmin:Identity:LoginEmailMismatch";
        public const string LoginEmailMismatchAndDuplicateEmail = "AbpAdmin:Identity:LoginEmailMismatchAndDuplicateEmail";
        public const string InvalidNicknameAndDuplicateLogin = "AbpAdmin:Identity:InvalidNicknameAndDuplicateLogin";
        public const string InvalidNicknameAndDuplicateLoginAndEmail = "AbpAdmin:Identity:InvalidNicknameAndDuplicateLoginAndEmail";
        public const string InvalidNicknameAndLoginEmailMismatch = "AbpAdmin:Identity:InvalidNicknameAndLoginEmailMismatch";
        public const string InvalidNicknameAndLoginEmailMismatchAndDuplicateEmail = "AbpAdmin:Identity:InvalidNicknameAndLoginEmailMismatchAndDuplicateEmail";
    }

    public static class DataDictionaries
    {
        public const string InvalidTagType = "AbpAdmin:DataDictionary:InvalidTagType";

        public const string DictionaryNotFound = "AbpAdmin:DataDictionary:DictionaryNotFound";

        public const string ItemNotFound = "AbpAdmin:DataDictionary:ItemNotFound";

        public const string DictionaryCodeAlreadyExists = "AbpAdmin:DataDictionary:DictionaryCodeAlreadyExists";

        public const string DuplicateItemCode = "AbpAdmin:DataDictionary:DuplicateItemCode";

        public const string StaticStructureLocked = "AbpAdmin:DataDictionary:StaticStructureLocked";
    }

    public static class OpenIddict
    {
        public const string BuiltInScopeName = "AbpAdmin:OpenIddictBuiltInScopeName";

        public const string InvalidAbsoluteUri = "AbpAdmin:OpenIddictInvalidAbsoluteUri";

        public const string InvalidJsonWebKeySet = "AbpAdmin:OpenIddictInvalidJsonWebKeySet";

        public const string PublicClientCannotHaveCredentials = "AbpAdmin:OpenIddictPublicClientCannotHaveCredentials";

        public const string ConfidentialClientRequiresCredential = "AbpAdmin:OpenIddictConfidentialClientRequiresCredential";

        public const string CannotRemoveLastCredential = "AbpAdmin:OpenIddictCannotRemoveLastCredential";

        public const string GenerateAccessTokenNotAllowed = "AbpAdmin:OpenIddictGenerateAccessTokenNotAllowed";

        public const string ScopeNotAssigned = "AbpAdmin:OpenIddictScopeNotAssigned";

        public const string GenerateAccessTokenFailed = "AbpAdmin:OpenIddictGenerateAccessTokenFailed";

        public const string SubjectRequired = "AbpAdmin:OpenIddictSubjectRequired";

        public const string SeedRootUrlMissing = "AbpAdmin:OpenIddictSeedRootUrlMissing";
    }

    public static class Account
    {
        public const string ImpersonationTargetUserNotFound = "AbpAdmin:ImpersonationTargetUserNotFound";

        public const string ImpersonationTenantNotFound = "AbpAdmin:ImpersonationTenantNotFound";

        public const string ImpersonationTenantAdminNotFound = "AbpAdmin:ImpersonationTenantAdminNotFound";

        public const string ImpersonatorUserNotFound = "AbpAdmin:ImpersonatorUserNotFound";

        public const string ImpersonationTokenExchangeFailed = "AbpAdmin:ImpersonationTokenExchangeFailed";

        public const string EmailNotRegistered = "AbpAdmin:EmailNotRegistered";

        public const string CannotRemoveLastExternalLogin = "AbpAdmin:CannotRemoveLastExternalLogin";
        public const string RemoveExternalLoginFailed = "AbpAdmin:RemoveExternalLoginFailed";
        public const string AuthenticatorKeyMissing = "AbpAdmin:AuthenticatorKeyMissing";
        public const string InvalidAuthenticatorCode = "AbpAdmin:InvalidAuthenticatorCode";
        public const string SetTwoFactorEnabledFailed = "AbpAdmin:SetTwoFactorEnabledFailed";
        public const string CannotDelegateToSelf = "AbpAdmin:CannotDelegateToSelf";
        public const string InvalidDelegationPeriod = "AbpAdmin:InvalidDelegationPeriod";
        public const string DelegationNotFound = "AbpAdmin:DelegationNotFound";
        public const string DelegationNotActive = "AbpAdmin:DelegationNotActive";
        public const string CaptchaNotConfigured = "AbpAdmin:CaptchaNotConfigured";
        public const string CaptchaFailed = "AbpAdmin:CaptchaFailed";
        public const string PasskeyAttestationFailed = "AbpAdmin:PasskeyAttestationFailed";
        public const string PasskeyRemoveFailed = "AbpAdmin:PasskeyRemoveFailed";
        public const string PasskeyAssertionFailed = "AbpAdmin:PasskeyAssertionFailed";

        public const string InvalidEmailConfirmationCode = "AbpAdmin:InvalidEmailConfirmationCode";

        public const string InvalidPhoneConfirmationCode = "AbpAdmin:InvalidPhoneConfirmationCode";

        public const string InvalidTwoFactorCode = "AbpAdmin:InvalidTwoFactorCode";

        public const string InvalidMagicLink = "AbpAdmin:InvalidMagicLink";

        public const string InvalidRecoveryCode = "AbpAdmin:InvalidRecoveryCode";

        public const string LinkedAccountInvalidCredentials = "AbpAdmin:LinkedAccountInvalidCredentials";

        public const string LinkedAccountAlreadyLinked = "AbpAdmin:LinkedAccountAlreadyLinked";

        public const string LinkedAccountSelfNotAllowed = "AbpAdmin:LinkedAccountSelfNotAllowed";

        public const string LinkedAccountNotFound = "AbpAdmin:LinkedAccountNotFound";

        public const string LinkedAccountSwitchFailed = "AbpAdmin:LinkedAccountSwitchFailed";

        public const string TwoFactorNoConfirmedProvider = "AbpAdmin:TwoFactorNoConfirmedProvider";

        public const string TwoFactorRequiresConfirmedProvider = "AbpAdmin:TwoFactorRequiresConfirmedProvider";

        public const string OpenIddictAuthorityNotConfigured = "AbpAdmin:OpenIddictAuthorityNotConfigured";
    }

    public static class Files
    {
        public const string ShareLinkExpired = "AbpAdmin:FileShareLinkExpired";
        public const string ShareLinkInvalid = "AbpAdmin:FileShareLinkInvalid";
        public const string StorageQuotaExceeded = "AbpAdmin:FileStorageQuotaExceeded";
        public const string ContentMismatch = "AbpAdmin:Files:ContentMismatch";
    }

    public static class TextTemplates
    {
        public const string TemplateNotFound = "AbpAdmin:TextTemplateNotFound";
    }

    public static class VirtualFileExplorer
    {
        public const string FileNotFound = "AbpAdmin:VirtualFileNotFound";
    }

    public static class RateLimiting
    {
        public const string OperationRateLimitExceeded = "AbpAdmin:OperationRateLimitExceeded";

        public const string OperationBanned = "AbpAdmin:OperationBanned";

        public const string DuplicateSubmit = "AbpAdmin:DuplicateSubmit";
    }

    public static class Imaging
    {
        public const string AvatarTooLarge = "AbpAdmin:AvatarTooLarge";

        public const string ImageProcessingBusy = "AbpAdmin:ImageProcessingBusy";

        public const string InvalidImageContent = "AbpAdmin:InvalidImageContent";

        public const string InvalidImageExtension = "AbpAdmin:InvalidImageExtension";
    }

    public static class Gdpr
    {
        public const string RequestIntervalNotElapsed = "AbpAdmin:Gdpr:RequestIntervalNotElapsed";

        public const string InvalidDownloadToken = "AbpAdmin:Gdpr:InvalidDownloadToken";

        public const string DataNotReady = "AbpAdmin:Gdpr:DataNotReady";

        public const string IncorrectPassword = "AbpAdmin:Gdpr:IncorrectPassword";

        public const string UserDeletionFailed = "AbpAdmin:Gdpr:UserDeletionFailed";
    }

    public static class Monitoring
    {
        public const string CacheMonitorRedisDisabled = "AbpAdmin:CacheMonitorRedisDisabled";

        public const string CacheMonitorKeyNotAllowed = "AbpAdmin:CacheMonitorKeyNotAllowed";
    }

    public static class ScheduledJobs
    {
        public const string InvalidCronExpression = "AbpAdmin:InvalidCronExpression";

        public const string UnknownJobType = "AbpAdmin:ScheduledJobUnknownJobType";

        public const string ScheduledJobNameAlreadyExists = "AbpAdmin:ScheduledJobNameAlreadyExists";

        public const string ScheduledJobDisabled = "AbpAdmin:ScheduledJobDisabled";
    }

    public static class Notifications
    {
        public const string SmsAliyunCredentialNotConfigured = "AbpAdmin:SmsAliyunCredentialNotConfigured";

        public const string SmsTencentCloudCredentialNotConfigured = "AbpAdmin:SmsTencentCloudCredentialNotConfigured";

        public const string SmsTemplateNotConfigured = "AbpAdmin:SmsTemplateNotConfigured";

        public const string SmsSendFailed = "AbpAdmin:SmsSendFailed";

        public const string SmsEndpointBlocked = "AbpAdmin:SmsEndpointBlocked";

        public const string OnlyFailedNotificationCanRetry = "AbpAdmin:OnlyFailedNotificationCanRetry";

        public const string InvalidBroadcastTarget = "AbpAdmin:InvalidBroadcastTarget";

        public const string InvalidBroadcastMethods = "AbpAdmin:InvalidBroadcastMethods";

        public const string EmptyUserIds = "AbpAdmin:EmptyUserIds";

        public const string TenantScopeSwitchDenied = "AbpAdmin:NotificationTenantScopeSwitchDenied";
    }

    public static class EntityRestore
    {
        public const string OnlyUpdated = "AbpAdmin:EntityRestoreOnlyUpdated";
        public const string EntityTypeNotAllowed = "AbpAdmin:EntityRestoreEntityTypeNotAllowed";
        public const string EntityTypeNotResolvable = "AbpAdmin:EntityRestoreEntityTypeNotResolvable";
        public const string OnlyGuidKeyed = "AbpAdmin:EntityRestoreOnlyGuidKeyed";
        public const string InvalidEntityId = "AbpAdmin:EntityRestoreInvalidEntityId";
        public const string EntityNotFound = "AbpAdmin:EntityRestoreEntityNotFound";
        public const string NothingToRestore = "AbpAdmin:EntityRestoreNothingToRestore";
        public const string UpdateFailed = "AbpAdmin:EntityRestoreUpdateFailed";
    }

    public static class EntityChange
    {
        public const string NotFound = "AbpAdmin:EntityChangeNotFound";
        public const string EntityMismatch = "AbpAdmin:EntityChangeEntityMismatch";
    }
}
