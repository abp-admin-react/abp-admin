import { DownOutlined, PlusOutlined } from '@ant-design/icons';
import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormSwitch,
  ProFormText,
  ProFormTextArea,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess, useLocation, useModel, useSearchParams } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Dropdown,
  Flex,
  Grid,
  type MenuProps,
  Modal,
  Space,
  Tag,
} from 'antd';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  createRole,
  deleteRole,
  type IdentityRoleDto,
  queryRoles,
  type RoleWriteContext,
  updateRole,
} from '@/abp/identity';
import { refreshRolePermissionSession } from '@/abp/rolePermissionSession';
import ClaimModal from '@/components/ClaimModal';
import DataScopeModal from '@/components/DataScopeModal';
import { identityOrgHelpHeader } from '@/components/IdentityOrgHelp';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { isNotFound } from '@/requestErrorConfig';
import RolePermissionEditor from './components/RolePermissionEditor';
import RoleUsersDrawer from './components/RoleUsersDrawer';
import { adminRoleLabel, isBuiltInAdmin } from './components/rolePresentation';

const ROLE_REMARK_MAX_LENGTH = 300;

type RoleFormValues = {
  name: string;
  isDefault?: boolean;
  remark?: string;
  configurePermissions?: boolean;
};

const RoleForm: React.FC<{
  context: RoleWriteContext;
  record?: IdentityRoleDto;
  onSuccess: () => void;
  onConfigureNewRole?: (role: IdentityRoleDto) => void;
}> = ({ context, record, onSuccess, onConfigureNewRole }) => {
  const { message } = App.useApp();
  const admin = isBuiltInAdmin(record?.name);
  const isStatic = record?.isStatic === true || admin;
  const clearDefault = admin && record?.isDefault;
  const editLabel = clearDefault
    ? '取消自动分配'
    : isStatic
      ? '编辑备注'
      : '编辑角色';
  const pending = React.useRef<IdentityRoleDto | undefined>(undefined);
  const generation = React.useRef(0);
  useEffect(
    () => () => {
      generation.current++;
      pending.current = undefined;
    },
    [],
  );
  return (
    <ModalForm<RoleFormValues>
      title={record ? editLabel : '新建角色'}
      trigger={
        record ? (
          <Button type="link" size="small" style={{ paddingInline: 0 }}>
            {isStatic ? editLabel : '编辑'}
          </Button>
        ) : (
          <Button
            id="role-create"
            type="primary"
            icon={<PlusOutlined aria-hidden />}
          >
            新建角色
          </Button>
        )
      }
      width={480}
      submitter={
        clearDefault
          ? { searchConfig: { submitText: '停止自动分配' } }
          : undefined
      }
      initialValues={{
        name: record?.name,
        isDefault: admin ? false : (record?.isDefault ?? false),
        configurePermissions: false,
        remark: record?.extraProperties?.Remark ?? '',
      }}
      modalProps={{
        destroyOnHidden: true,
        afterClose: () => {
          generation.current++;
          const role = pending.current;
          pending.current = undefined;
          if (role) onConfigureNewRole?.(role);
        },
      }}
      onFinish={async (values) => {
        const attempt = ++generation.current;
        const name = isStatic && record ? record.name : values.name;
        if (!admin && isBuiltInAdmin(name.trim())) {
          message.error('admin 是系统保留的角色名，请更换名称。');
          return false;
        }
        const input = {
          name,
          isDefault: admin
            ? false
            : ((isStatic ? undefined : values.isDefault) ??
              record?.isDefault ??
              false),
          isPublic: record?.isPublic ?? false,
          extraProperties: { Remark: values.remark?.trim() ?? '' },
        };
        try {
          if (record) {
            await updateRole(
              record.id,
              {
                ...input,
                concurrencyStamp: record.concurrencyStamp,
              },
              context,
            );
          } else {
            const created = await createRole(input, context);
            if (attempt !== generation.current) return true;
            if (onConfigureNewRole && values.configurePermissions) {
              if (created?.id && created.name) pending.current = created;
              else
                message.warning(
                  '角色已创建，请刷新列表并从该角色的「菜单权限」继续。',
                );
            }
          }
        } catch (error) {
          if (!isNotFound(error)) throw error;
          if (!record) {
            message.error('创建角色的服务不可用，请稍后重试。');
            return false;
          }
          message.warning('角色已不存在，正在刷新列表。');
          onSuccess();
          return true;
        }
        message.success(record ? '已更新' : '已创建');
        onSuccess();
        return true;
      }}
    >
      {clearDefault && (
        <Alert
          type="warning"
          showIcon
          title={`${adminRoleLabel(context.expectedTenantId)}存在旧版默认角色标记`}
          description="后台自助注册已关闭。保存后将清除旧设置，已有成员仍需另行核对。"
        />
      )}
      <ProFormText
        name="name"
        label="名称"
        disabled={isStatic}
        rules={[{ required: true, message: '请输入角色名称' }]}
      />
      <ProFormTextArea
        name="remark"
        label="备注"
        fieldProps={{
          maxLength: ROLE_REMARK_MAX_LENGTH,
          autoSize: { minRows: 2, maxRows: 4 },
        }}
      />
      {!isStatic && record?.isDefault && (
        <ProFormSwitch
          name="isDefault"
          label="保留旧版默认角色标记"
          extra="会员注册不使用后台角色。关闭后无法重新开启，已有员工授权保持不变。"
        />
      )}
      {!record && onConfigureNewRole && (
        <ProFormSwitch
          name="configurePermissions"
          label="创建后配置菜单权限"
          extra="角色先创建，权限需另行保存。取消授权操作会保留角色。"
        />
      )}
    </ModalForm>
  );
};

type RolesPageProps = Pick<
  React.ComponentProps<typeof RolePermissionEditor>,
  'permissionGuidance'
>;

function RolesPage(props: RolesPageProps) {
  const access = useAccess();
  const { initialState } = useModel('@@initialState');
  if (!access.canManageRoles) return null;
  const session = JSON.stringify([
    initialState?.currentTenant?.id,
    initialState?.currentUser?.userid,
    initialState?.sessionGeneration,
    access.canUpdateRoles,
    access.canManageClaimTypes,
    access.canManageRoleDataScopes,
    access.canDeleteRoles,
    access.canViewEmployeeContact,
    access.canViewEmployeeSecurity,
    initialState?.dataScopeVersion,
    access.canManageUsers,
    access.canManageOrganizationUnits,
  ]);
  return <RoleList {...props} key={session} />;
}

const RoleList: React.FC<RolesPageProps> = ({ permissionGuidance }) => {
  const { message } = App.useApp();
  const [modal, dialogs] = Modal.useModal();
  const { initialState, setInitialState } = useModel('@@initialState');
  const tenant = initialState?.currentTenant;
  const userId = initialState?.currentUser?.userid;
  const writeContext = useMemo(
    () =>
      userId
        ? {
            expectedUserId: userId,
            expectedTenantId: tenant?.id ?? null,
          }
        : undefined,
    [userId, tenant?.id],
  );
  const sessionKey = JSON.stringify([
    tenant?.id,
    userId,
    initialState?.sessionGeneration,
  ]);
  const [permissionTarget, setPermissionTarget] = useState<{
    role: IdentityRoleDto;
    sessionKey: string;
  }>();
  const [claimTarget, setClaimTarget] = useState<IdentityRoleDto>();
  const [usersTarget, setUsersTarget] = useState<IdentityRoleDto>();
  const [dataScopeTarget, setDataScopeTarget] = useState<IdentityRoleDto>();
  const access = useAccess();
  const [params, setParams] = useSearchParams();
  const { state } = useLocation();
  const menuId = access.canManageRolePermissions
    ? params.get('menuId') || undefined
    : undefined;
  const { menuTitle, menuPath, permissionName, permissionTitle } = (state ??
    {}) as {
    menuTitle?: unknown;
    menuPath?: unknown;
    permissionName?: unknown;
    permissionTitle?: unknown;
  };
  const button =
    menuId && typeof permissionName === 'string' && permissionName
      ? permissionName
      : undefined;
  const menuLabel = typeof menuTitle === 'string' ? menuTitle : '所选菜单';
  const buttonLabel =
    typeof permissionTitle === 'string' ? permissionTitle : '所选按钮';
  const permissionRoleId = permissionTarget?.role.id;
  const closePermissionEditor = useCallback(() => {
    setPermissionTarget(undefined);
    if (!permissionRoleId) return;
    const triggerId = `role-permissions-${permissionRoleId}`;
    requestAnimationFrame(() =>
      (
        document.getElementById(triggerId) ??
        document.getElementById('role-create')
      )?.focus(),
    );
  }, [permissionRoleId]);

  useEffect(() => {
    setPermissionTarget((target) =>
      access.canManageRolePermissions && target?.sessionKey === sessionKey
        ? target
        : undefined,
    );
  }, [sessionKey, access.canManageRolePermissions]);

  const canCheckUsage =
    access.canManageUsers && access.canManageOrganizationUnits;
  const compact = Grid.useBreakpoint().xs;
  const refreshSession = (roleName: string) => {
    void refreshRolePermissionSession(
      roleName,
      initialState,
      setInitialState,
    ).catch(() => message.warning('当前会话的权限未能刷新，请刷新页面。'));
  };
  const columns = useMemo(() => {
    const columns: ProColumns<IdentityRoleDto>[] = [
      {
        title: '名称',
        dataIndex: 'name',
        sorter: true,
        width: compact ? 158 : 250,
        render: (_, record) => (
          <Space size={4} wrap>
            <span>{record.name}</span>
            {canCheckUsage && (
              <Button
                size="small"
                type="link"
                onClick={() => setUsersTarget(record)}
              >
                使用情况
              </Button>
            )}
            {isBuiltInAdmin(record.name) ? (
              <Tag color="blue">{adminRoleLabel(tenant?.id)}</Tag>
            ) : (
              record.isStatic && <Tag>系统</Tag>
            )}
            {record.isDefault && <Tag color="warning">旧版默认角色</Tag>}
          </Space>
        ),
      },
      {
        title: '备注',
        dataIndex: ['extraProperties', 'Remark'],
        sorter: 'extraProperties.Remark',
        ellipsis: true,
      },
      {
        title: '操作',
        valueType: 'option',
        hideInTable: !(
          (access.canManageUsers && !canCheckUsage) ||
          access.canManageRolePermissions ||
          access.canManageRoleDataScopes ||
          access.canUpdateRoles ||
          access.canDeleteRoles
        ),
        width: compact ? 146 : 236,
        fixed: 'right',
        render: (_, record) => {
          const items: MenuProps['items'] = [];
          if (access.canUpdateRoles && access.canManageClaimTypes) {
            items.push({
              key: 'claims',
              label: '身份属性',
              onClick: () => setClaimTarget(record),
            });
          }
          if (access.canManageRoleDataScopes && !isBuiltInAdmin(record.name)) {
            items.push({
              key: 'data-scope',
              label: '数据范围',
              onClick: () => setDataScopeTarget(record),
            });
          }
          if (
            writeContext &&
            !record.isStatic &&
            !isBuiltInAdmin(record.name) &&
            access.canDeleteRoles
          ) {
            items.push({
              key: 'delete',
              label: '删除角色',
              danger: true,
              onClick: () =>
                modal.confirm({
                  title: `确认删除角色「${record.name}」？`,
                  content: canCheckUsage
                    ? '删除前需先解除用户和部门绑定。请先核对该角色的使用情况。'
                    : '删除前需先解除用户和部门绑定。',
                  okText: '删除角色',
                  okButtonProps: { danger: true },
                  cancelText: '取消',
                  focusable: { autoFocusButton: 'cancel' },
                  onOk: async () => {
                    try {
                      await deleteRole(record.id, writeContext);
                      message.success('已删除');
                    } catch (error) {
                      if (!isNotFound(error)) throw error;
                      message.warning('角色已不存在，正在刷新列表。');
                    }
                    list.refresh();
                  },
                }),
            });
          }
          const showUsers = () => setUsersTarget(record);
          if (items.length && access.canManageUsers && !canCheckUsage) {
            items.unshift({
              key: 'users',
              label: '直接成员',
              onClick: showUsers,
            });
          }
          const actions = [
            writeContext && access.canUpdateRoles && (
              <RoleForm
                context={writeContext}
                key={`edit-${sessionKey}-${record.id}`}
                record={record}
                onSuccess={() => list.refresh()}
              />
            ),
            access.canManageRolePermissions && (
              <Button
                key="perms"
                id={`role-permissions-${record.id}`}
                size="small"
                type="link"
                style={{ paddingInline: 0 }}
                onClick={() =>
                  setPermissionTarget({ role: record, sessionKey })
                }
              >
                {isBuiltInAdmin(record.name) ? '查看权限' : '菜单权限'}
              </Button>
            ),
            items.length > 0 ? (
              <Dropdown
                key="more"
                menu={{ items }}
                trigger={['click']}
                autoFocus
              >
                <Button
                  type="link"
                  size="small"
                  aria-haspopup="menu"
                  aria-label={`更多操作 ${record.name}`}
                  style={{ paddingInline: 0 }}
                >
                  更多
                  <DownOutlined aria-hidden />
                </Button>
              </Dropdown>
            ) : (
              access.canManageUsers &&
              !canCheckUsage && (
                <Button
                  key="users"
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  onClick={showUsers}
                >
                  直接成员
                </Button>
              )
            ),
          ];
          return compact ? (
            <Flex align="center" wrap gap={6}>
              {actions}
            </Flex>
          ) : (
            actions
          );
        },
      },
    ];
    return columns;
  }, [
    compact,
    canCheckUsage,
    sessionKey,
    tenant?.id,
    writeContext,
    modal,
    message,
    access.canUpdateRoles,
    access.canManageClaimTypes,
    access.canManageRoleDataScopes,
    access.canManageUsers,
    access.canDeleteRoles,
    access.canManageRolePermissions,
  ]);

  const list = useProQuery(queryRoles, {
    name: '角色',
    remember: true,
    detailId: usersTarget?.id,
    restoreDetail: (id, rows) => {
      if (canCheckUsage) setUsersTarget(rows.find((item) => item.id === id));
    },
    columns,
    search: { placeholder: '搜索角色名称或备注' },
  });

  return (
    <PageContainer {...identityOrgHelpHeader('roles', '角色')}>
      {dialogs}
      {menuId && (
        <Space wrap>
          <span>
            选择角色并点击「菜单权限」，定位到「
            {button ? `${menuLabel} › ${buttonLabel}` : menuLabel}」
          </span>
          <Button
            type="link"
            onClick={() => {
              const next = new URLSearchParams(params);
              next.delete('menuId');
              setParams(next, { replace: true });
            }}
          >
            取消定位
          </Button>
        </Space>
      )}
      <div className="admin-table-toolbar">
        {list.searchBox}
        {writeContext && access.canCreateRoles && (
          <RoleForm
            context={writeContext}
            key={`create-${sessionKey}-${!!access.canManageRolePermissions}`}
            onSuccess={() => list.refresh()}
            onConfigureNewRole={
              userId && access.canManageRolePermissions
                ? (role) => setPermissionTarget({ role, sessionKey })
                : undefined
            }
          />
        )}
      </div>
      <ProTable<IdentityRoleDto>
        {...listDefaults}
        aria-label="角色"
        rowKey="id"
        columns={columns}
        pagination={{ defaultPageSize: 10, hideOnSinglePage: true }}
        {...list.queryProps}
      />

      {userId &&
        access.canManageRolePermissions &&
        permissionTarget?.sessionKey === sessionKey && (
          <RolePermissionEditor
            key={JSON.stringify([permissionTarget.role.id, menuId, button])}
            role={permissionTarget.role}
            initialMenuId={menuId}
            initialPermissionName={button}
            initialMenuPath={
              typeof menuPath === 'string' ? menuPath : undefined
            }
            userId={userId}
            chainEnabled={initialState?.moduleAvailability?.states.Chain}
            permissionGuidance={permissionGuidance}
            tenantId={tenant?.id ?? undefined}
            tenantName={tenant?.name ?? undefined}
            onClose={closePermissionEditor}
            onStaleRole={() => list.refresh()}
            onRefreshSession={() => refreshSession(permissionTarget.role.name)}
          />
        )}
      {claimTarget && (
        <ClaimModal
          key={claimTarget.id}
          title={`身份属性 - ${claimTarget.name}`}
          roleId={claimTarget.id}
          onClose={() => setClaimTarget(undefined)}
        />
      )}
      {usersTarget && (
        <RoleUsersDrawer
          key={usersTarget.id}
          role={usersTarget}
          onClose={() => setUsersTarget(undefined)}
        />
      )}
      <DataScopeModal
        allowEmployee
        open={!!dataScopeTarget && access.canManageRoleDataScopes}
        title={`数据范围 - ${dataScopeTarget?.name || ''}`}
        roleName={dataScopeTarget?.name}
        onSaved={refreshSession}
        onClose={() => setDataScopeTarget(undefined)}
      />
    </PageContainer>
  );
};

export default RolesPage;
