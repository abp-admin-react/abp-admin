import { describe, expect, it } from 'vitest';
import access from './access';

describe('access', () => {
  const employee = { employeeSession: { direct: true, isBuiltIn: false } };
  const employeePolicies = {
    'AbpIdentity.Users': true,
    'AbpIdentity.Users.Update': true,
    'AbpAdmin.Identity.Users.ManageAccess': true,
  };
  const memberPolicies = {
    'AbpAdmin.Members': true,
    'AbpAdmin.Members.ManageStatus': true,
    'AbpAdmin.Members.Unlink': true,
  };

  it.each([
    [true, false, false, true],
    [true, true, false, false],
    [true, false, true, false],
    [true, true, true, false],
    [false, true, true, false],
  ])(
    '员工查询 %s、联系方式 %s、安全信息 %s、编辑 %s 分别按有效授权判断',
    (users, contact, security, update) => {
      const grantedPolicies = {
        'AbpIdentity.Users': users,
        'AbpAdmin.Identity.Users.ViewContact': contact,
        'AbpAdmin.Identity.Users.ViewSecurity': security,
        'AbpIdentity.Users.Update': update,
      };
      expect(access({ grantedPolicies })).toMatchObject({
        canManageUsers: users,
        canViewEmployeeContact: users && contact,
        canViewEmployeeSecurity: users && security,
        canUpdateUsers: update,
      });
    },
  );

  it('员工准入管理和会员管理分别授权', () => {
    expect(
      access({ currentUser: employee, grantedPolicies: employeePolicies }),
    ).toMatchObject({
      canManageEmployeeAccess: true,
      canViewMembers: false,
      canChangeMemberStatus: false,
      canUnlinkMember: false,
    });
    expect(
      access({ currentUser: employee, grantedPolicies: memberPolicies }),
    ).toMatchObject({
      canManageEmployeeAccess: false,
      canViewMembers: true,
      canChangeMemberStatus: true,
      canUnlinkMember: false,
    });
    expect(
      access({
        currentUser: employee,
        grantedPolicies: { ...memberPolicies, ...employeePolicies },
      }),
    ).toMatchObject({
      canManageEmployeeAccess: true,
      canChangeMemberStatus: true,
      canUnlinkMember: true,
    });
  });

  it.each([undefined, { direct: false, isBuiltIn: true }])(
    '非本人会话保留获准的查询，隐藏敏感操作',
    (employeeSession) => {
      const permissions = access({
        currentUser: { employeeSession },
        grantedPolicies: { ...employeePolicies, ...memberPolicies },
      });
      expect(permissions).toMatchObject({
        canViewMembers: true,
        canManageEmployeeAccess: false,
        canChangeMemberStatus: false,
        canUnlinkMember: false,
      });
    },
  );

  it('只有建档或只有管理准入的操作员不能直接开通员工', () => {
    const permissions = access({
      currentUser: employee,
      grantedPolicies: {
        'AbpIdentity.Users.Create': true,
        'AbpAdmin.Identity.Users.ManageAccess': true,
      },
    });
    expect(permissions.canCreateUsers).toBe(true);
    expect(permissions.canManageEmployeeAccess).toBe(false);
  });
  it.each([
    ['AbpAdmin.Collection.Payments.View', true, false, false],
    ['AbpAdmin.Collection.Collections', true, true, false],
    ['AbpAdmin.Collection.Network.Admin', true, true, true],
    ['AbpAdmin.Collection.WithdrawAdmin', false, false, true],
    ['SettingUi.ShowSettingPage', true, false, true],
  ])(
    '资金工作区沿用各类记录独立授权：%s',
    (permission, receipts, deposits, withdrawals) => {
      const grantedPolicies = { [permission]: true };
      expect(access({ grantedPolicies })).toMatchObject({
        canOpenPaymentWorkspace: receipts,
        canViewDepositRecords: deposits,
        canOpenWithdrawalWorkspace: withdrawals,
        canViewTrade: true,
      });
      expect(
        access({ grantedPolicies, currentTenant: { isAvailable: true } }),
      ).toMatchObject({
        canOpenPaymentWorkspace: false,
        canViewDepositRecords: false,
        canOpenWithdrawalWorkspace: false,
        canViewTrade: false,
      });
    },
  );
  it('平台只读授权允许独立页面，写入动作分别由服务端子权限控制', () => {
    const grantedPolicies = {
      'AbpTenantManagement.Tenants': true,
      'AbpAdmin.Editions': true,
      'AbpAdmin.Languages': true,
      'AbpAdmin.TextTemplates': true,
    };
    const host = access({ grantedPolicies });
    expect(host).toMatchObject({
      canManageTenants: true,
      canCreateTenants: false,
      canUpdateTenants: false,
      canDeleteTenants: false,
      canManageTenantConnectionStrings: false,
      canManageEditions: true,
      canUpdateEditions: false,
      canManageLanguages: true,
      canCreateLanguages: false,
      canUpdateLanguages: false,
      canDeleteLanguages: false,
      canManageTextTemplates: true,
      canUpdateTextTemplates: false,
    });
    expect(
      access({
        grantedPolicies: {
          ...grantedPolicies,
          'AbpTenantManagement.Tenants.Update': true,
          'AbpAdmin.Editions.Update': true,
          'AbpAdmin.Languages.Update': true,
        },
        currentTenant: { isAvailable: true },
      }),
    ).toMatchObject({
      canUpdateTenants: false,
      canUpdateEditions: false,
      canUpdateLanguages: true,
    });
  });

  it('Webhook 发送记录权限独立进入页面', () => {
    expect(
      access({ grantedPolicies: { 'AbpAdmin.Webhooks.SendRecords': true } }),
    ).toMatchObject({
      canOpenWebhookWorkspace: true,
      canManageWebhooks: false,
      canManageWebhookSendRecords: true,
    });
  });

  it('仅调账审批可进入凭证工作区，但不加载凭证接口', () => {
    expect(
      access({ grantedPolicies: { 'Finance.Adjust.Approve': true } }),
    ).toMatchObject({
      canViewFinance: true,
      canOpenFinanceVouchersWorkspace: true,
      canViewFinanceManualAdjusts: true,
      canViewFinanceVouchers: false,
    });
  });

  it('用户余额调账独立授权并允许进入资金账务目录', () => {
    const grantedPolicies = {
      'AbpAdmin.Collection.BalanceAdjustments.View': true,
      'AbpAdmin.Collection.BalanceAdjustments.Create': true,
      'AbpAdmin.Collection.BalanceAdjustments.Approve': true,
    };
    const host = access({ grantedPolicies });
    expect(host.canViewFinance).toBe(true);
    expect(host.canViewBalanceAdjustments).toBe(true);
    expect(host.canCreateBalanceAdjustments).toBe(true);
    expect(host.canApproveBalanceAdjustments).toBe(true);
    expect(host.canApproveOwnBalanceAdjustments).toBe(false);
    expect(host.canViewFinanceConfiguration).toBe(false);
    const tenant = access({
      grantedPolicies,
      currentTenant: { isAvailable: true },
    });
    expect(tenant.canViewBalanceAdjustments).toBe(false);
    expect(tenant.canApproveBalanceAdjustments).toBe(false);
  });

  it('提现管理员可以进入集中钱包配置', () => {
    expect(
      access({ grantedPolicies: { 'AbpAdmin.Collection.WithdrawAdmin': true } })
        .canManageCollectionWallets,
    ).toBe(true);
    expect(access({}).canManageCollectionWallets).toBe(false);
  });

  it('渠道目录允许只持有设置权限的宿主进入', () => {
    const grantedPolicies = { 'SettingUi.ShowSettingPage': true };
    const host = access({ grantedPolicies });
    expect(host.canManagePaymentSettings).toBe(true);
    expect(host.canViewPaymentChannel).toBe(true);
    expect(host.canViewWeb3).toBe(true);
    expect(host.canViewTrade).toBe(true);
    expect(host.canViewCollectionPayments).toBe(false);
    const tenant = access({
      grantedPolicies,
      currentTenant: { isAvailable: true },
    });
    expect(tenant.canManagePaymentSettings).toBe(false);
    expect(tenant.canViewPaymentChannel).toBe(false);
    expect(tenant.canViewWeb3).toBe(false);
    expect(tenant.canViewTrade).toBe(false);
    expect(tenant.canViewFinance).toBe(false);
  });

  it('按服务端的宿主限制显示订单和用户余额查询', () => {
    const grantedPolicies = {
      'AbpAdmin.Ordering.Orders': true,
      'AbpAdmin.Collection.Collections': true,
    };
    const tenant = access({
      grantedPolicies,
      currentTenant: { isAvailable: true },
    });
    expect(tenant.canViewOrders).toBe(false);
    expect(access({ grantedPolicies }).canViewOrders).toBe(true);
    expect(tenant.canViewMemberFunds).toBe(false);
    expect(access({ grantedPolicies }).canViewMemberFunds).toBe(true);
  });

  it.each([
    ['AbpAdmin.Collection.Collections', true, false],
    ['AbpAdmin.Collection.Network.Admin', true, true],
    ['AbpAdmin.Collection.WithdrawAdmin', true, true],
    ['SettingUi.ShowSettingPage', false, true],
  ])(
    'Web3 分别按角色授权运营与配置 (%s)',
    (permission, operations, configuration) => {
      const grantedPolicies = { [permission]: true };
      const host = access({ grantedPolicies });
      expect(host.canViewWeb3).toBe(true);
      expect(host.canViewWeb3Operations).toBe(operations);
      expect(host.canManageWeb3Configuration).toBe(configuration);
      const tenant = access({
        grantedPolicies,
        currentTenant: { isAvailable: true },
      });
      expect(tenant.canViewWeb3Operations).toBe(false);
      expect(tenant.canManageWeb3Configuration).toBe(false);
      expect(access({}).canViewWeb3).toBe(false);
    },
  );

  it('only allows host users with the Collection payment-view policy', () => {
    const grantedPolicies = { 'AbpAdmin.Collection.Payments.View': true };

    expect(access({ grantedPolicies }).canViewCollectionPayments).toBe(true);
    expect(
      access({ grantedPolicies, currentTenant: { isAvailable: true } })
        .canViewCollectionPayments,
    ).toBe(false);
    expect(access({ grantedPolicies: {} }).canViewCollectionPayments).toBe(
      false,
    );
  });

  it('keeps refund and reconcile permissions separate and host only', () => {
    const view = { 'AbpAdmin.Collection.Payments.View': true };
    const refund = { 'AbpAdmin.Collection.Payments.Refund': true };
    const reconcile = { 'AbpAdmin.Collection.Payments.Reconcile': true };
    expect(
      access({ grantedPolicies: { ...view, ...refund } })
        .canRefundCollectionPayments,
    ).toBe(true);
    expect(
      access({ grantedPolicies: { ...view, ...refund } })
        .canReconcileCollectionPayments,
    ).toBe(false);
    expect(
      access({ grantedPolicies: refund }).canRefundCollectionPayments,
    ).toBe(false);
    expect(
      access({ grantedPolicies: { ...view, ...reconcile } })
        .canReconcileCollectionPayments,
    ).toBe(true);
    expect(
      access({
        grantedPolicies: { ...view, ...refund, ...reconcile },
        currentTenant: { isAvailable: true },
      }).canRefundCollectionPayments,
    ).toBe(false);
  });

  it('查看用户列表不代表可以管理角色或授予权限', () => {
    const result = access({ grantedPolicies: { 'AbpIdentity.Users': true } });
    expect(result.canManageUsers).toBe(true);
    expect(result.canManageRoles).toBe(false);
    expect(result.canManageUserPermissions).toBe(false);
    expect(result.canManageUserRoles).toBe(false);
  });

  it('缺少授权时不按角色名称推断页面权限', () => {
    expect(
      access({
        currentUser: { userid: '1', name: 'operator', roles: ['admin'] },
      }).canManageUsers,
    ).toBe(false);
    expect(access(undefined).canManageUsers).toBe(false);
  });
});
