import { STORAGE_KEYS } from '@/abp/storageKeys';
import type { AppCurrentUser } from './app';

export default function access(
  initialState:
    | {
        currentUser?: AppCurrentUser;
        grantedPolicies?: Record<string, boolean>;
        currentTenant?: { isAvailable?: boolean };
      }
    | undefined,
) {
  const policies = initialState?.grantedPolicies ?? {};
  const canManageUsers = !!policies['AbpIdentity.Users'];
  const directEmployee =
    initialState?.currentUser?.employeeSession?.direct === true;
  const financeShell =
    typeof localStorage !== 'undefined' &&
    localStorage.getItem(STORAGE_KEYS.financeShellAccess) === '1';
  const isHost = !initialState?.currentTenant?.isAvailable;
  const canViewOwnOrders = isHost && !!policies['AbpAdmin.Ordering.Orders'];
  const canViewAllOrders =
    isHost && !!policies['AbpAdmin.Ordering.Orders.ViewAll'];
  const canManagePaymentSettings =
    isHost && !!policies['SettingUi.ShowSettingPage'];
  const canViewDepositRecords =
    isHost &&
    (!!policies['AbpAdmin.Collection.Collections'] ||
      !!policies['AbpAdmin.Collection.Network.Admin']);
  const canOpenWithdrawalWorkspace =
    canManagePaymentSettings ||
    (isHost &&
      (!!policies['AbpAdmin.Collection.WithdrawAdmin'] ||
        !!policies['AbpAdmin.Collection.Network.Admin']));
  const canViewWeb3Operations =
    isHost &&
    (!!policies['AbpAdmin.Collection.Collections'] ||
      !!policies['AbpAdmin.Collection.WithdrawAdmin'] ||
      !!policies['AbpAdmin.Collection.Network.Admin']);
  const canManageWeb3Configuration =
    canManagePaymentSettings ||
    (isHost &&
      (!!policies['AbpAdmin.Collection.Network.Admin'] ||
        !!policies['AbpAdmin.Collection.WithdrawAdmin']));
  const canViewBalanceAdjustments =
    isHost && !!policies['AbpAdmin.Collection.BalanceAdjustments.View'];
  const canManageSettings = !!policies['SettingUi.ShowSettingPage'];
  const canManageEmailing = !!policies['SettingManagement.Emailing'];
  const canManageTimezone = !!policies['SettingManagement.TimeZone'];
  const canManageNotificationChannels = canManageEmailing || canManageSettings;
  const canManageTenantPolicy = isHost && canManageSettings;
  const canManageTenants = isHost && !!policies['AbpTenantManagement.Tenants'];
  const canManageEditions = isHost && !!policies['AbpAdmin.Editions'];
  const canManageLanguages = !!policies['AbpAdmin.Languages'];
  const canManageTextTemplates = !!policies['AbpAdmin.TextTemplates'];
  const canManageWebhooks = !!policies['AbpAdmin.Webhooks.Subscriptions'];
  const canManageWebhookSendRecords =
    !!policies['AbpAdmin.Webhooks.SendRecords'];
  const canViewFinanceLedger =
    !!policies['Finance.Ledger.View'] || financeShell;
  const financeAgentScoped =
    !!policies['Finance.Scope.Agent'] && !policies['Finance.Scope.All'];
  const canViewFinanceOverviewStats =
    canViewFinanceLedger && !financeAgentScoped;
  const canViewFinanceAccounts =
    canViewFinanceLedger || !!policies['Finance.Account.Manage'];
  const canViewFinanceRules = !!policies['Finance.Rule.View'] || financeShell;
  const canViewFinancePeriod =
    !!policies['Finance.Period.View'] || financeShell;
  const canViewFinanceConfiguration =
    canViewFinanceAccounts ||
    canViewFinanceRules ||
    canViewFinancePeriod ||
    canManagePaymentSettings;
  const canViewFinanceVouchers =
    !!policies['Finance.Voucher.View'] || financeShell;
  const canViewFinanceManualAdjusts =
    canViewFinanceVouchers ||
    !!policies['Finance.Adjust.Create'] ||
    !!policies['Finance.Adjust.Submit'] ||
    !!policies['Finance.Adjust.Approve'] ||
    !!policies['Finance.Adjust.Reject'] ||
    !!policies['Finance.Adjust.Reverse'];
  return {
    isHostContext: isHost,
    canManageUsers,
    canViewEmployeeContact:
      canManageUsers && !!policies['AbpAdmin.Identity.Users.ViewContact'],
    canViewEmployeeSecurity:
      canManageUsers && !!policies['AbpAdmin.Identity.Users.ViewSecurity'],
    canManageEmployeeAccess:
      directEmployee &&
      !!policies['AbpIdentity.Users.Update'] &&
      !!policies['AbpAdmin.Identity.Users.ManageAccess'],
    canViewMembers: !!policies['AbpAdmin.Members'],
    canChangeMemberStatus:
      directEmployee &&
      !!policies['AbpAdmin.Members'] &&
      !!policies['AbpAdmin.Members.ManageStatus'],
    canUnlinkMember:
      directEmployee &&
      !!policies['AbpAdmin.Members'] &&
      !!policies['AbpAdmin.Members.Unlink'] &&
      !!policies['AbpIdentity.Users'],
    canManageRoles: !!policies['AbpIdentity.Roles'],
    canCreateUsers: !!policies['AbpIdentity.Users.Create'],
    canUpdateUsers: !!policies['AbpIdentity.Users.Update'],
    canDeleteUsers: !!policies['AbpIdentity.Users.Delete'],
    canManageUserRoles: !!policies['AbpIdentity.Users.Update.ManageRoles'],
    canManageUserPermissions: !!policies['AbpIdentity.Users.ManagePermissions'],
    canCreateRoles: !!policies['AbpIdentity.Roles.Create'],
    canUpdateRoles: !!policies['AbpIdentity.Roles.Update'],
    canDeleteRoles: !!policies['AbpIdentity.Roles.Delete'],
    canManageRolePermissions: !!policies['AbpIdentity.Roles.ManagePermissions'],
    canManageRoleDataScopes: !!policies['AbpAdmin.DataScopes.Manage'],
    canManageTenants,
    canCreateTenants:
      canManageTenants && !!policies['AbpTenantManagement.Tenants.Create'],
    canUpdateTenants:
      canManageTenants && !!policies['AbpTenantManagement.Tenants.Update'],
    canDeleteTenants:
      canManageTenants && !!policies['AbpTenantManagement.Tenants.Delete'],
    canManageTenantConnectionStrings:
      canManageTenants &&
      !!policies['AbpTenantManagement.Tenants.ManageConnectionStrings'],
    canManageHostFeatures:
      !!policies['FeatureManagement.ManageHostFeatures'] && isHost,
    canManageEmailing,
    canManageEmailingTest: !!policies['SettingManagement.Emailing.Test'],
    canManageTimezone,
    canManageLanguages,
    canCreateLanguages:
      canManageLanguages && !!policies['AbpAdmin.Languages.Create'],
    canUpdateLanguages:
      canManageLanguages && !!policies['AbpAdmin.Languages.Update'],
    canDeleteLanguages:
      canManageLanguages && !!policies['AbpAdmin.Languages.Delete'],
    canChangeDefaultLanguage: !!policies['AbpAdmin.Languages.ChangeDefault'],
    canManageLanguageTexts: !!policies['AbpAdmin.LanguageTexts'],
    canEditLanguageTexts: !!policies['AbpAdmin.LanguageTexts.Edit'],
    canManageOrganizationUnits: !!policies['AbpAdmin.OrganizationUnits'],
    canCreateOrganizationUnits: !!policies['AbpAdmin.OrganizationUnits.Create'],
    canUpdateOrganizationUnits: !!policies['AbpAdmin.OrganizationUnits.Update'],
    canDeleteOrganizationUnits: !!policies['AbpAdmin.OrganizationUnits.Delete'],
    canManageOrganizationUnitMembers:
      !!policies['AbpAdmin.OrganizationUnits.ManageMembers'],
    canManageOrganizationUnitRoles:
      !!policies['AbpAdmin.OrganizationUnits.ManageRoles'],
    canManageClaimTypes: !!policies['AbpAdmin.ClaimTypes'],
    canCreateClaimTypes: !!policies['AbpAdmin.ClaimTypes.Create'],
    canUpdateClaimTypes: !!policies['AbpAdmin.ClaimTypes.Update'],
    canDeleteClaimTypes: !!policies['AbpAdmin.ClaimTypes.Delete'],
    canManageSecurityLogs: !!policies['AbpAdmin.SecurityLogs'],
    canManageSessions: !!policies['AbpAdmin.Sessions'],
    canRevokeSessions: !!policies['AbpAdmin.Sessions.Revoke'],
    canManageAuditLogs: !!policies['AbpAdmin.AuditLogs'],
    canManageOperationLogs: !!policies['AbpAdmin.OperationLogs'],
    canExportAuditLogs: !!policies['AbpAdmin.AuditLogs.Export'],
    canHandleAuditLogErrors: !!policies['AbpAdmin.AuditLogs.HandleErrors'],
    canRestoreEntityChange: !!policies['AbpAdmin.AuditLogs.Restore'],
    canManageWebhooks,
    canOpenWebhookWorkspace: canManageWebhooks || canManageWebhookSendRecords,
    canCreateWebhookSubscriptions:
      !!policies['AbpAdmin.Webhooks.Subscriptions.Create'],
    canUpdateWebhookSubscriptions:
      !!policies['AbpAdmin.Webhooks.Subscriptions.Update'],
    canDeleteWebhookSubscriptions:
      !!policies['AbpAdmin.Webhooks.Subscriptions.Delete'],
    canManageWebhookSendRecords,
    canResendWebhookSendRecords:
      !!policies['AbpAdmin.Webhooks.SendRecords.Resend'],
    canDeleteWebhookSendRecords:
      !!policies['AbpAdmin.Webhooks.SendRecords.Delete'],
    canManageOpenIddict: !!policies['AbpAdmin.OpenIddict'] && isHost,
    canManageOpenIddictApplications:
      !!policies['AbpAdmin.OpenIddict.Applications'] && isHost,
    canManageOpenIddictScopes:
      !!policies['AbpAdmin.OpenIddict.Scopes'] && isHost,
    canCreateOpenIddictApplication:
      !!policies['AbpAdmin.OpenIddict.Applications.Create'] && isHost,
    canUpdateOpenIddictApplication:
      !!policies['AbpAdmin.OpenIddict.Applications.Update'] && isHost,
    canDeleteOpenIddictApplication:
      !!policies['AbpAdmin.OpenIddict.Applications.Delete'] && isHost,
    canManageOpenIddictApplicationPermissions:
      !!policies['AbpAdmin.OpenIddict.Applications.ManagePermissions'] &&
      isHost,
    canCreateOpenIddictScope:
      !!policies['AbpAdmin.OpenIddict.Scopes.Create'] && isHost,
    canUpdateOpenIddictScope:
      !!policies['AbpAdmin.OpenIddict.Scopes.Update'] && isHost,
    canDeleteOpenIddictScope:
      !!policies['AbpAdmin.OpenIddict.Scopes.Delete'] && isHost,
    canGenerateOpenIddictAccessToken:
      !!policies['AbpAdmin.OpenIddict.Applications.GenerateAccessToken'] &&
      isHost,
    canManageOpenIddictTokens:
      !!policies['AbpAdmin.OpenIddict.Tokens'] && isHost,
    canRevokeTokens: !!policies['AbpAdmin.OpenIddict.Tokens.Revoke'] && isHost,
    canPruneTokens: !!policies['AbpAdmin.OpenIddict.Tokens.Prune'] && isHost,
    canManageEditions,
    canCreateEditions:
      canManageEditions && !!policies['AbpAdmin.Editions.Create'],
    canUpdateEditions:
      canManageEditions && !!policies['AbpAdmin.Editions.Update'],
    canDeleteEditions:
      canManageEditions && !!policies['AbpAdmin.Editions.Delete'],
    canManageEditionFeatures:
      !!policies['AbpAdmin.Editions.ManageFeatures'] && isHost,
    canManageTenantFeatures:
      !!policies['AbpTenantManagement.Tenants.ManageFeatures'] && isHost,
    canManageFiles: !!policies['EasyAbp.FileManagement.File'],
    canCreateFile: !!policies['EasyAbp.FileManagement.File.Create'],
    canUpdateFile: !!policies['EasyAbp.FileManagement.File.Update'],
    canDeleteFile: !!policies['EasyAbp.FileManagement.File.Delete'],
    canMoveFile: !!policies['EasyAbp.FileManagement.File.Move'],
    canGetFileDownloadInfo:
      !!policies['EasyAbp.FileManagement.File.GetDownloadInfo'],
    canManageTextTemplates,
    canUpdateTextTemplates:
      canManageTextTemplates && !!policies['AbpAdmin.TextTemplates.Update'],
    canEditNonSandboxedTemplates:
      !!policies['AbpAdmin.TextTemplates.EditNonSandboxedContents'],
    canManageBackgroundJobs: !!policies['AbpAdmin.BackgroundJobs'],
    canRetryBackgroundJobs: !!policies['AbpAdmin.BackgroundJobs.Retry'],
    canAbandonBackgroundJobs: !!policies['AbpAdmin.BackgroundJobs.Abandon'],
    canDeleteBackgroundJobs: !!policies['AbpAdmin.BackgroundJobs.Delete'],
    canManageScheduledJobs: !!policies['AbpAdmin.ScheduledJobs'],
    canCreateScheduledJobs: !!policies['AbpAdmin.ScheduledJobs.Create'],
    canUpdateScheduledJobs: !!policies['AbpAdmin.ScheduledJobs.Update'],
    canDeleteScheduledJobs: !!policies['AbpAdmin.ScheduledJobs.Delete'],
    canTriggerScheduledJobs: !!policies['AbpAdmin.ScheduledJobs.Trigger'],
    canManageVirtualFileExplorer: !!policies['AbpAdmin.VirtualFileExplorer'],
    canViewServerMonitor: !!policies['AbpAdmin.ServerMonitor'],
    canViewCacheMonitor: !!policies['AbpAdmin.CacheMonitor'],
    canManageCache: !!policies['AbpAdmin.CacheMonitor.Manage'],
    canManageSettings,
    canOpenCompatibilitySettings:
      canManageSettings || canManageEmailing || canManageTimezone,
    canManageNotificationChannels,
    canManageTenantPolicy,
    canOpenNotificationWorkspace:
      canManageNotificationChannels ||
      !!policies['EasyAbp.NotificationService.Notification.Manage'],
    canOpenTenantWorkspace:
      isHost &&
      (canManageTenantPolicy || !!policies['AbpTenantManagement.Tenants']),
    canOpenLoginSecurityWorkspace:
      canManageSettings || !!policies['AbpAdmin.SecurityLogs'],
    canOpenAuditWorkspace:
      canManageSettings || !!policies['AbpAdmin.AuditLogs'],
    canOpenLanguageWorkspace:
      canManageTimezone || !!policies['AbpAdmin.Languages'],
    canViewModuleManagement: isHost && !!policies['AbpAdmin.ModuleManagement'],
    canUpdateModuleManagement:
      isHost &&
      !!policies['AbpAdmin.ModuleManagement'] &&
      !!policies['AbpAdmin.ModuleManagement.Update'],
    canUpdateSettings: !!policies['AbpAdmin.SettingUi.Update'],
    canManageBizDataScopeDemo: !!policies['BizTemplate.DataScopeDemo'],
    canOpenDataScopeExtension:
      !!policies['BizTemplate.DataScopeDemo'] ||
      (!!policies['AbpAdmin.DataScopes.Manage'] &&
        !!policies['AbpIdentity.Roles']),
    canViewOrders: canViewOwnOrders || canViewAllOrders,
    canOpenOrderWorkspace:
      canViewOwnOrders || canViewAllOrders || canManagePaymentSettings,
    canOpenPaymentWorkspace:
      canManagePaymentSettings ||
      canViewDepositRecords ||
      (isHost && !!policies['AbpAdmin.Collection.Payments.View']),
    canViewDepositRecords,
    canOpenWithdrawalWorkspace,
    canViewOwnOrders,
    canViewAllOrders,
    canViewCollections: !!policies['AbpAdmin.Collection.Collections'],
    canViewMemberFunds: isHost && !!policies['AbpAdmin.Collection.Collections'],
    canViewCollectionPayments:
      !!policies['AbpAdmin.Collection.Payments.View'] && isHost,
    canReconcileCollectionPayments:
      !!policies['AbpAdmin.Collection.Payments.View'] &&
      !!policies['AbpAdmin.Collection.Payments.Reconcile'] &&
      isHost,
    canRefundCollectionPayments:
      !!policies['AbpAdmin.Collection.Payments.View'] &&
      !!policies['AbpAdmin.Collection.Payments.Refund'] &&
      isHost,
    canViewTrade:
      canViewOwnOrders ||
      canViewAllOrders ||
      canViewDepositRecords ||
      canOpenWithdrawalWorkspace ||
      canManagePaymentSettings ||
      (isHost && !!policies['AbpAdmin.Collection.Payments.View']),
    canManagePaymentSettings,
    canViewPaymentChannel:
      isHost &&
      (!!policies['AbpAdmin.Collection.Payments.View'] ||
        !!policies['SettingUi.ShowSettingPage']),
    canViewWeb3: canViewWeb3Operations || canManageWeb3Configuration,
    canViewWeb3Operations,
    canManageWeb3Configuration,
    canAdminNetwork: !!policies['AbpAdmin.Collection.Network.Admin'],
    canConfigureCollectionNetwork:
      isHost &&
      (!!policies['AbpAdmin.Collection.Network.Admin'] ||
        !!policies['SettingUi.ShowSettingPage']),
    canManageCollectionWallets:
      isHost &&
      (!!policies['AbpAdmin.Collection.Network.Admin'] ||
        !!policies['AbpAdmin.Collection.WithdrawAdmin']),
    canViewBalanceAdjustments,
    canCreateBalanceAdjustments:
      canViewBalanceAdjustments &&
      !!policies['AbpAdmin.Collection.BalanceAdjustments.Create'],
    canApproveBalanceAdjustments:
      canViewBalanceAdjustments &&
      !!policies['AbpAdmin.Collection.BalanceAdjustments.Approve'],
    canRejectBalanceAdjustments:
      canViewBalanceAdjustments &&
      !!policies['AbpAdmin.Collection.BalanceAdjustments.Reject'],
    canApproveOwnBalanceAdjustments:
      canViewBalanceAdjustments &&
      !!policies['AbpAdmin.Collection.BalanceAdjustments.ApproveOwn'],
    canAdminWithdrawals: !!policies['AbpAdmin.Collection.WithdrawAdmin'],
    canExportUsers: !!policies['AbpAdmin.Identity.Users.Export'],
    canImpersonateTenants:
      !!policies['AbpAdmin.Impersonation.Tenant'] && isHost,
    canImpersonateUsers: !!policies['AbpAdmin.Impersonation.User'],
    canViewDataDictionary:
      !!policies['EasyAbp.Abp.DataDictionary.DataDictionary'],
    canCreateDataDictionary:
      !!policies['EasyAbp.Abp.DataDictionary.DataDictionary.Create'],
    canUpdateDataDictionary:
      !!policies['EasyAbp.Abp.DataDictionary.DataDictionary.Update'],
    canDeleteDataDictionary:
      !!policies['EasyAbp.Abp.DataDictionary.DataDictionary.Delete'],
    canManageNotifications:
      !!policies['EasyAbp.NotificationService.Notification.Manage'],
    canManageMenus: !!policies['AbpAdmin.Menus'],
    canCreateMenus: !!policies['AbpAdmin.Menus.Create'],
    canUpdateMenus: !!policies['AbpAdmin.Menus.Update'],
    canDeleteMenus: !!policies['AbpAdmin.Menus.Delete'],
    canManageTenantPackages: !!policies['AbpAdmin.TenantPackages'] && isHost,
    canCreateTenantPackages:
      !!policies['AbpAdmin.TenantPackages.Create'] && isHost,
    canUpdateTenantPackages:
      !!policies['AbpAdmin.TenantPackages.Update'] && isHost,
    canDeleteTenantPackages:
      !!policies['AbpAdmin.TenantPackages.Delete'] && isHost,

    canViewFinanceLedger,
    canViewFinanceOverviewStats,
    canOpenFinanceOverview:
      canViewFinanceOverviewStats || canViewFinanceConfiguration,
    canViewFinanceReconcile: canViewFinanceLedger && !financeAgentScoped,
    canExportFinanceLedger: !!policies['Finance.Ledger.Export'] || financeShell,
    canManageFinanceAccounts:
      !!policies['Finance.Account.Manage'] || financeShell,
    canViewFinanceAccounts,
    canViewFinanceRules,
    canViewFinanceVouchers,
    canViewFinanceManualAdjusts,
    canOpenFinanceVouchersWorkspace:
      canViewFinanceVouchers || canViewFinanceManualAdjusts,
    canReverseFinanceVouchers:
      !!policies['Finance.Voucher.Reverse'] || financeShell,
    canCreateFinanceAdjust: !!policies['Finance.Adjust.Create'] || financeShell,
    canApproveFinanceAdjust:
      !!policies['Finance.Adjust.Approve'] || financeShell,
    canSubmitFinanceAdjust: !!policies['Finance.Adjust.Submit'] || financeShell,
    canRejectFinanceAdjust: !!policies['Finance.Adjust.Reject'] || financeShell,
    canReverseFinanceAdjust:
      !!policies['Finance.Adjust.Reverse'] || financeShell,
    canApproveOwnFinanceAdjust: !!policies['Finance.Adjust.ApproveOwn'],
    canRunFinanceReconcile: !!policies['Finance.Reconcile.Run'] || financeShell,
    canViewFinancePeriod,
    canViewFinanceBizDocs: !!policies['Finance.BizDoc.View'] || financeShell,
    canViewFinanceBalances: !!policies['Finance.Balance.View'] || financeShell,
    canFinanceScopeAgent: financeAgentScoped,
    canViewFinanceConfiguration,
    canViewFinance:
      canViewFinanceConfiguration ||
      canViewFinanceManualAdjusts ||
      !!policies['Finance.BizDoc.View'] ||
      !!policies['Finance.Balance.View'] ||
      canViewBalanceAdjustments,
  };
}
