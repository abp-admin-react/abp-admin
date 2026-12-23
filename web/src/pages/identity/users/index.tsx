import { PlusOutlined, SettingOutlined } from '@ant-design/icons';
import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useModel, useSearchParams } from '@umijs/max';
import {
  App,
  Button,
  Drawer,
  Grid,
  Modal,
  type ModalFuncProps,
  Space,
  Tabs,
  Tag,
  theme,
} from 'antd';
import { useEffect, useRef, useState } from 'react';
import type { GridQuery } from '@/abp/gridQuery';
import {
  getAssignableRoles,
  type IdentityRoleDto,
  queryIdentityUsers,
  type IdentityUserGridRowDto as User,
} from '@/abp/identity';
import { userDisplayName, userOptionLabel } from '@/abp/userNickname';
import ClaimModal from '@/components/ClaimModal';
import { identityOrgHelpHeader } from '@/components/IdentityOrgHelp';
import PermissionModal from '@/components/PermissionModal';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';
import { useMenuPaths } from '@/hooks/useMenuPaths';
import { isNotFound } from '@/requestErrorConfig';
import { SecurityLogList } from '../security-logs';
import { SessionList } from '../sessions';
import EmployeeDetails, { LoginStatus } from './components/EmployeeDetails';
import UserExportMenu from './components/UserExportMenu';
import { ResetPasswordForm, UserForm } from './components/UserForms';
import UserRowActions, {
  EmployeeSecurityActions,
} from './components/UserRowActions';
import './index.less';

const admissionLabels = {
  enabled: '已开通',
  pending: '待核实',
  revoked: '已撤销',
} as const;
const basicStatuses = {
  active: '启用',
  inactive: '停用',
} as const;
const statuses = {
  ...basicStatuses,
  locked: '已冻结',
} as const;
const statusColors = {
  active: 'success',
  inactive: 'default',
  locked: 'warning',
} as const;
const dateFormat = new Intl.DateTimeFormat('zh-CN', {
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  hour12: false,
  timeZone: 'UTC',
});
const securityColumns = {
  emailConfirmed: { show: false },
  isLocked: { show: false },
  twoFactorEnabled: { show: false },
  accessFailedCount: { show: false },
};

function yesNo(value: boolean | null | undefined) {
  return value == null ? (
    '—'
  ) : value ? (
    <Tag color="blue">是</Tag>
  ) : (
    <Tag>否</Tag>
  );
}

function UserList({
  preferenceKey,
  employeeId,
}: {
  preferenceKey: string;
  employeeId: string | null;
}) {
  const { token } = theme.useToken();
  const { message } = App.useApp();
  const [modal, dialogs] = Modal.useModal();
  const pending = useRef<{ user: User; destroy: () => void } | null>(null);
  const confirmFor = (user: User) => (options: ModalFuncProps) => {
    const { destroy } = modal.confirm({
      ...options,
      onOk: async () => {
        try {
          await options.onOk?.();
        } catch (error) {
          if (isNotFound(error))
            message.warning('员工不存在或已超出管理范围，请核对最新名单。');
          reload();
        }
      },
      afterClose: () => {
        if (pending.current?.destroy === destroy) pending.current = null;
      },
    });
    pending.current = { user, destroy };
  };
  const access = useAccess();
  const canEditSecurity =
    access.canUpdateUsers && access.canViewEmployeeSecurity;
  const paths = useMenuPaths();
  const canChooseDepartments =
    access.canManageOrganizationUnits &&
    access.canManageOrganizationUnitMembers;
  const canOpenMember =
    access.canViewMembers && paths.has('/administration/members');
  const showSessions =
    access.canViewEmployeeSecurity &&
    access.canManageSessions &&
    paths.has('/administration/identity/sessions');
  const showLogs =
    access.canViewEmployeeSecurity &&
    access.canManageSecurityLogs &&
    paths.has('/administration/identity/security-logs');
  const compact = Grid.useBreakpoint().xs;
  const { initialState } = useModel('@@initialState');
  const currentUserId = initialState?.currentUser?.userid;
  const [roles, setRoles] = useState<IdentityRoleDto[]>([]);
  const [editing, setEditing] = useState<User>();
  const [resetting, setResetting] = useState<User>();
  const [permissions, setPermissions] = useState<User>();
  const [claims, setClaims] = useState<User>();
  const [detail, setDetail] = useState<User>();
  const [activity, setActivity] = useState<User>();
  const [exportQuery, setExportQuery] = useState<GridQuery>();

  useEffect(() => {
    let current = true;
    if (access.canManageUserRoles) {
      getAssignableRoles()
        .then(({ items }) => {
          if (current)
            setRoles([
              ...new Map(items.map((role) => [role.name, role])).values(),
            ]);
        })
        .catch(() => undefined);
    }
    return () => {
      current = false;
    };
  }, [access.canManageUserRoles]);

  const canOpenSecurity = (user: User) =>
    user.canViewSecurity &&
    (showSessions ||
      (showLogs && !!user.userName) ||
      (canEditSecurity &&
        user.canUpdate &&
        (!user.isBuiltIn ||
          (user.isLocked === true && user.id !== currentUserId))));

  function reload() {
    setActivity(undefined);
    setDetail(undefined);
    list.refresh();
  }
  const columns: ProColumns<User>[] = [
    {
      dataIndex: 'nickname',
      hideInSetting: true,
      sorter: true,
      title: '昵称',
      minWidth: 140,
      width: compact ? 156 : 240,
      ellipsis: true,
      defaultSortOrder: 'ascend',
      render: (_, data) =>
        data && (
          <span className="identity-account">
            <span
              className="identity-account-initial"
              style={{
                color: token.colorPrimary,
                background: token.colorPrimaryBg,
              }}
              aria-hidden="true"
            >
              {userDisplayName(data).slice(0, 1).toUpperCase()}
            </span>
            <Button
              type="link"
              size="small"
              style={{ paddingInline: 0, minWidth: 0 }}
              onClick={() => setDetail(data)}
            >
              <strong>{userDisplayName(data)}</strong>
            </Button>
            {data.isBuiltIn && (
              <Tag color="blue">
                {initialState?.currentTenant?.id
                  ? '租户管理员'
                  : '平台超级管理员'}
              </Tag>
            )}
          </span>
        ),
    },
    {
      dataIndex: 'admission',
      sorter: { multiple: 96 },
      title: '后台准入',
      width: 116,
      valueEnum: admissionLabels,
      render: (_, data) =>
        data && (
          <Tag
            color={
              data.admission === 'enabled'
                ? 'success'
                : data.admission === 'pending'
                  ? 'warning'
                  : 'default'
            }
          >
            {admissionLabels[data.admission]}
          </Tag>
        ),
    },
    {
      dataIndex: 'status',
      sorter: { multiple: 95 },
      title: '账号状态',
      width: 116,
      valueEnum: access.canViewEmployeeSecurity ? statuses : basicStatuses,
      render: (_, data) => {
        const status =
          access.canViewEmployeeSecurity && data.canViewSecurity
            ? data.status
            : data.isActive
              ? 'active'
              : 'inactive';
        return <Tag color={statusColors[status]}>{statuses[status]}</Tag>;
      },
    },
    {
      dataIndex: 'name',
      sorter: { multiple: 98 },
      title: '姓名',
      width: 140,
      minWidth: 110,
    },
    {
      dataIndex: 'email',
      sorter: Boolean(access.canViewEmployeeContact),
      search: access.canViewEmployeeContact ? undefined : false,
      title: '邮箱',
      width: 225,
      ellipsis: true,
    },
    {
      dataIndex: 'creationTime',
      sorter: { multiple: 94 },
      title: '创建时间（UTC）',
      width: 194,
      renderText: (value) => (value ? dateFormat.format(new Date(value)) : ''),
    },
    {
      dataIndex: 'phoneNumber',
      sorter: Boolean(access.canViewEmployeeContact),
      search: access.canViewEmployeeContact ? undefined : false,
      title: '手机号',
      width: 160,
    },
  ];
  if (access.canViewEmployeeSecurity)
    columns.push(
      {
        dataIndex: 'emailConfirmed',
        sorter: { multiple: 92 },
        title: '邮箱已确认',
        width: 120,
        render: (_, row) =>
          row.canViewSecurity ? yesNo(row.emailConfirmed) : '—',
      },
      {
        dataIndex: 'isLocked',
        sorter: { multiple: 91 },
        title: '冻结',
        width: 106,
        render: (_, row) => (row.canViewSecurity ? yesNo(row.isLocked) : '—'),
      },
      {
        dataIndex: 'twoFactorEnabled',
        sorter: { multiple: 90 },
        title: '双因素',
        width: 110,
        render: (_, row) =>
          row.canViewSecurity ? yesNo(row.twoFactorEnabled) : '—',
      },
      {
        dataIndex: 'accessFailedCount',
        sorter: { multiple: 89 },
        title: '失败次数',
        width: 112,
        render: (_, row) =>
          row.canViewSecurity ? (row.accessFailedCount ?? '—') : '—',
      },
    );
  columns.push({
    dataIndex: 'id',
    sorter: { multiple: 88 },
    title: '员工 ID',
    width: 300,
  });
  if (
    access.canUpdateUsers ||
    access.canManageEmployeeAccess ||
    canOpenMember ||
    showSessions ||
    showLogs ||
    access.canManageUserPermissions ||
    access.canImpersonateUsers ||
    access.canDeleteUsers
  ) {
    columns.push({
      key: 'actions',
      hideInSetting: true,
      fixed: 'right',
      valueType: 'option',
      title: '操作',
      width: compact ? 84 : access.canUpdateUsers ? 208 : 156,
      minWidth: 80,
      render: (_, data) =>
        data && (
          <UserRowActions
            compact={compact}
            record={data}
            confirm={confirmFor(data)}
            onEdit={setEditing}
            onPermissions={setPermissions}
            onClaims={setClaims}
            canOpenMember={canOpenMember}
            onActivity={canOpenSecurity(data) ? setActivity : undefined}
            onReload={reload}
          />
        ),
    });
  }
  const list = useProQuery(queryIdentityUsers, {
    onQueryChange: setExportQuery,
    name: '员工账号',
    remember: true,
    detailId: detail?.id,
    restoreDetail: (id, rows) => setDetail(rows.find((item) => item.id === id)),
    initialFilters: employeeId
      ? [
          {
            field: 'id',
            join: 'and',
            conditions: [{ op: 'eq', value: employeeId }],
          },
        ]
      : [],
    columns,
    search: { label: '搜索员工', placeholder: '搜索员工昵称、姓名或登录名' },
    kinds: {
      creationTime: 'date',
      emailConfirmed: 'boolean',
      isLocked: 'boolean',
      twoFactorEnabled: 'boolean',
      accessFailedCount: 'number',
      id: 'uuid',
    },
  });

  useEmployeeDirectoryRefresh(list.refresh);

  function reconcileEmployees(rows: User[]) {
    const current = (user?: User) =>
      user && rows.find((item) => item.id === user.id);
    const keepDraft = (user?: User) => {
      const latest = current(user);
      if (
        !latest?.canUpdate ||
        latest.isBuiltIn ||
        latest.canViewContact !== user?.canViewContact ||
        latest.canViewSecurity !== user.canViewSecurity ||
        latest.canManageDepartments !== user.canManageDepartments ||
        latest.canManageRoles !== user.canManageRoles
      )
        return;
      return user;
    };
    setDetail(current);
    setActivity((user) => {
      const latest = current(user);
      return latest && canOpenSecurity(latest) ? latest : undefined;
    });
    setEditing(keepDraft);
    setResetting(keepDraft);
    setPermissions((user) => {
      const latest = current(user);
      return latest?.canManagePermissions ? latest : undefined;
    });
    setClaims((user) => {
      const latest = current(user);
      return latest?.canUpdate && !latest.isBuiltIn ? latest : undefined;
    });
    const dialog = pending.current;
    if (
      dialog &&
      JSON.stringify(current(dialog.user)) !== JSON.stringify(dialog.user)
    ) {
      dialog.destroy();
    }
  }

  useEffect(() => {
    if (list.error) reconcileEmployees([]);
  }, [list.error]);

  const activityTabs = [];
  if (activity && showSessions) {
    activityTabs.push({
      key: 'sessions',
      label: '登录会话',
      children: (
        <SessionList
          employeeId={activity.id}
          employeeLabel={userOptionLabel(activity)}
        />
      ),
    });
  }
  if (activity?.userName && showLogs) {
    activityTabs.push({
      key: 'logs',
      label: '登录安全日志',
      children: <SecurityLogList loginName={activity.userName} />,
    });
  }
  return (
    <PageContainer {...identityOrgHelpHeader('users', '员工账号')}>
      {dialogs}
      <div className="identity-user-grid">
        <ProTable<User>
          {...listDefaults}
          aria-label="员工账号"
          onLoad={reconcileEmployees}
          columns={columns}
          {...list.queryProps}
          columnsState={{
            defaultValue: {
              phoneNumber: { show: false },
              id: { show: false },
              ...(access.canViewEmployeeSecurity && securityColumns),
            },
            persistenceKey: preferenceKey,
            persistenceType: 'localStorage',
          }}
          headerTitle={list.searchBox}
          options={{
            density: false,
            reload: false,
            setting: {
              draggable: false,
              showListItemOption: false,
              children: (
                <Button aria-label="列设置" icon={<SettingOutlined />}>
                  列设置
                </Button>
              ),
            },
          }}
          toolBarRender={() => [
            access.canExportUsers && (
              <UserExportMenu
                key="export"
                query={exportQuery}
                account={preferenceKey}
              />
            ),
            access.canCreateUsers && (
              <UserForm
                key="create"
                title="新建员工"
                trigger={
                  <Button type="primary" icon={<PlusOutlined />}>
                    新建员工
                  </Button>
                }
                tenantId={initialState?.currentTenant?.id}
                roles={roles}
                canManageDepartments={canChooseDepartments}
                canManageRoles={access.canManageUserRoles}
                canOpenAccess={access.canManageEmployeeAccess}
                canEditSecurity={canEditSecurity}
                onSuccess={reload}
              />
            ),
          ]}
          rowKey="id"
        />
      </div>
      {detail && (
        <Drawer
          open
          title={`员工详情 · ${userDisplayName(detail)}`}
          size={480}
          onClose={() => setDetail(undefined)}
          footer={
            <Space wrap>
              {access.canUpdateUsers &&
                detail.canUpdate &&
                !detail.isBuiltIn && (
                  <Button
                    type="primary"
                    onClick={() => {
                      setEditing(detail);
                      setDetail(undefined);
                    }}
                  >
                    编辑员工
                  </Button>
                )}
              {canOpenSecurity(detail) && (
                <Button
                  onClick={() => {
                    setActivity(detail);
                    setDetail(undefined);
                  }}
                >
                  登录与安全
                </Button>
              )}
              {canOpenMember && detail.memberId && (
                <Link
                  to={`/administration/members?memberId=${encodeURIComponent(detail.memberId)}`}
                >
                  查看关联会员
                </Link>
              )}
            </Space>
          }
        >
          <EmployeeDetails user={detail} />
        </Drawer>
      )}
      {activity && canOpenSecurity(activity) && (
        <Drawer
          open
          title={`登录与安全 · ${userOptionLabel(activity)}`}
          size="large"
          onClose={() => setActivity(undefined)}
        >
          <LoginStatus user={activity} />
          <EmployeeSecurityActions
            record={activity}
            confirm={confirmFor(activity)}
            onReset={setResetting}
            onReload={reload}
          />
          {activityTabs.length === 1
            ? activityTabs[0].children
            : activityTabs.length > 1 && <Tabs items={activityTabs} />}
        </Drawer>
      )}
      {access.canUpdateUsers && editing?.canUpdate && (
        <UserForm
          title="编辑员工"
          record={editing}
          onClose={() => setEditing(undefined)}
          hideActive={editing.id === currentUserId}
          tenantId={initialState?.currentTenant?.id}
          roles={roles}
          canManageDepartments={
            canChooseDepartments && editing.canManageDepartments
          }
          canManageRoles={access.canManageUserRoles && editing.canManageRoles}
          canViewContact={
            access.canViewEmployeeContact && editing.canViewContact
          }
          canEditSecurity={canEditSecurity && editing.canViewSecurity}
          onSuccess={reload}
        />
      )}
      {canEditSecurity && resetting?.canUpdate && resetting.canViewSecurity && (
        <ResetPasswordForm
          record={resetting}
          canViewContact={
            access.canViewEmployeeContact && resetting.canViewContact
          }
          onSuccess={reload}
          onClose={() => setResetting(undefined)}
        />
      )}
      {access.canManageUserPermissions && permissions?.canManagePermissions && (
        <PermissionModal
          open
          title={`额外权限 - ${userOptionLabel(permissions)}`}
          providerName="U"
          providerKey={permissions.id}
          onClose={() => setPermissions(undefined)}
        />
      )}
      {access.canManageClaimTypes &&
        access.canUpdateUsers &&
        claims?.canUpdate && (
          <ClaimModal
            key={claims.id}
            title={`身份属性 - ${userOptionLabel(claims)}`}
            userId={claims.id}
            onClose={() => setClaims(undefined)}
          />
        )}
    </PageContainer>
  );
}

export default function UsersPage() {
  const { initialState } = useModel('@@initialState');
  const [params] = useSearchParams();
  const employeeId = params.get('employeeId');
  const preferenceKey = `identity-users:columns:v2:${initialState?.currentTenant?.id ?? 'host'}:${initialState?.currentUser?.userid ?? 'anonymous'}`;
  const access = useAccess();
  if (!access.canManageUsers) return null;
  const session = JSON.stringify([
    preferenceKey,
    employeeId,
    initialState?.sessionGeneration,
    initialState?.menuRevision,
    initialState?.dataScopeVersion,
    access.canViewEmployeeContact,
    access.canViewEmployeeSecurity,
    access.canExportUsers,
    access.canViewMembers,
    access.canManageOrganizationUnits,
    access.canManageOrganizationUnitMembers,
    access.canManageSecurityLogs,
    access.canManageSessions,
    access.canRevokeSessions,
    access.canCreateUsers,
    access.canManageEmployeeAccess,
    access.canUpdateUsers,
    access.canManageUserRoles,
    access.canManageUserPermissions,
    access.canManageClaimTypes,
    access.canImpersonateUsers,
    access.canDeleteUsers,
  ]);
  return (
    <UserList
      key={session}
      preferenceKey={preferenceKey}
      employeeId={employeeId}
    />
  );
}
