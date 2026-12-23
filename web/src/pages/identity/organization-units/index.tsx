import {
  ModalForm,
  PageContainer,
  ProCard,
  type ProColumns,
  ProFormSelect,
  ProFormText,
  ProFormTextArea,
  ProFormTreeSelect,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useSearchParams } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Collapse,
  Dropdown,
  Empty,
  type MenuProps,
  Modal,
  Popconfirm,
  Space,
  Tree,
} from 'antd';
import type React from 'react';
import { useEffect, useMemo, useRef, useState } from 'react';
import { getAllRoles, searchUserOptions } from '@/abp/identity';
import {
  addOrganizationUnitMembers,
  addOrganizationUnitRoles,
  createOrganizationUnit,
  deleteOrganizationUnit,
  getOrganizationUnits,
  moveOrganizationUnit,
  type OrganizationUnitDto,
  type OrganizationUnitUserDto,
  queryOrganizationMembers,
  queryOrganizationRoles,
  removeOrganizationUnitMember,
  removeOrganizationUnitRole,
  updateOrganizationUnit,
} from '@/abp/identityAdmin';
import {
  userDisplayName,
  userOption,
  userOptionLabel,
} from '@/abp/userNickname';
import { identityOrgHelpHeader } from '@/components/IdentityOrgHelp';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';

import { useMenuPaths } from '@/hooks/useMenuPaths';
import { isNotFound } from '@/requestErrorConfig';
import { uuidPattern } from '@/utils/uuid';
import RoleUsersDrawer from '../roles/components/RoleUsersDrawer';

type OrgMember = OrganizationUnitUserDto;
type OrgRole = { id: string; name: string };

function parseIdentifierList(value?: string): string[] {
  const ids = value?.split(/[\s,，]+/).filter(Boolean) ?? [];
  return [...new Set(ids.map((id) => id.toLowerCase()))];
}

function IdentifierListField({ name, label }: { name: string; label: string }) {
  return (
    <ProFormTextArea
      name={name}
      label={label}
      fieldProps={{
        rows: 3,
        autoCapitalize: 'none',
        autoCorrect: 'off',
        spellCheck: false,
      }}
      formItemProps={{
        extra: '输入带连字符的完整 ID。多个 ID 可用换行或逗号分隔。',
        validateTrigger: 'onBlur',
      }}
      rules={[
        { required: true, whitespace: true, message: `请输入${label}` },
        {
          validator: async (_: unknown, value?: string) => {
            const ids = parseIdentifierList(value);
            if (
              ids.length === 0 ||
              ids.some((id) => !uuidPattern.test(id))
            ) {
              throw new Error(`请输入带连字符的完整${label}`);
            }
          },
        },
      ]}
    />
  );
}

function OrganizationUnitsPage() {
  const access = useAccess();
  return access.canManageOrganizationUnits ? (
    <DepartmentList
      key={JSON.stringify([
        access.canManageUsers,
        access.canViewEmployeeContact,
      ])}
    />
  ) : null;
}

const DepartmentList: React.FC = () => {
  const access = useAccess();
  const { message } = App.useApp();
  const [units, setUnits] = useState<OrganizationUnitDto[]>([]);
  const [params, setParams] = useSearchParams();
  const selectedId = params.get('departmentId') ?? undefined;
  const [loadFailed, setLoadFailed] = useState(false);
  const [loading, setLoading] = useState(true);
  const selected = units.find((unit) => unit.id === selectedId);
  const latestLoad = useRef(0);
  const [deleteTarget, setDeleteTarget] = useState<string>();
  const [deleting, setDeleting] = useState(false);
  const [renameModalOpen, setRenameModalOpen] = useState(false);
  const [moveModalOpen, setMoveModalOpen] = useState(false);

  const load = async () => {
    const request = ++latestLoad.current;
    setLoading(true);
    try {
      const result = await getOrganizationUnits();
      if (request !== latestLoad.current) return;
      setLoadFailed(false);
      setUnits(result);
    } catch {
      if (request !== latestLoad.current) return;
      setLoadFailed(true);
      setUnits([]);
    } finally {
      if (request === latestLoad.current) setLoading(false);
    }
  };

  useEffect(() => {
    void load();
    return () => {
      ++latestLoad.current;
    };
  }, []);

  useEffect(() => {
    setDeleteTarget(undefined);
  }, [selected?.id, access.canDeleteOrganizationUnits]);

  useEffect(() => {
    setRenameModalOpen(false);
    setMoveModalOpen(false);
  }, [selectedId]);

  useEffect(() => {
    if (!access.canUpdateOrganizationUnits) {
      setRenameModalOpen(false);
      setMoveModalOpen(false);
    }
  }, [access.canUpdateOrganizationUnits]);

  const { treeData } = useMemo(() => departmentTree(units), [units]);
  const movable = useMemo(
    () => (moveModalOpen ? departmentTree(units, selectedId) : undefined),
    [units, moveModalOpen, selectedId],
  );

  const departmentActions: MenuProps['items'] = [];
  if (selected && access.canUpdateOrganizationUnits) {
    departmentActions.push(
      {
        key: 'rename',
        label: '重命名',
        onClick: () => setRenameModalOpen(true),
      },
      { key: 'move', label: '移动部门', onClick: () => setMoveModalOpen(true) },
    );
  }
  if (selected && access.canDeleteOrganizationUnits) {
    departmentActions.push({
      key: 'delete',
      label: '删除部门',
      danger: true,
      onClick: () => setDeleteTarget(selected.id),
    });
  }

  return (
    <PageContainer {...identityOrgHelpHeader('org', '部门')}>
      <div className="admin-directory">
        <div data-inactive={!!selected}>
          <ProCard
            title="部门"
            loading={loading && !units.length}
            extra={
              access.canCreateOrganizationUnits && (
                <ModalForm
                  title="新建根部门"
                  trigger={<Button>新建根部门</Button>}
                  modalProps={{ destroyOnHidden: true }}
                  onFinish={async (values) => {
                    await createOrganizationUnit({
                      displayName: values.displayName,
                    });
                    message.success('已创建根部门');
                    await load();
                    return true;
                  }}
                >
                  <DepartmentNameField />
                </ModalForm>
              )
            }
          >
            {loadFailed ? (
              <Alert
                type="error"
                title="部门加载失败"
                action={<Button onClick={load}>重试</Button>}
              />
            ) : units.length ? (
              <Tree
                blockNode
                treeData={treeData}
                defaultExpandAll
                selectedKeys={selected ? [selected.id] : []}
                onSelect={(_, info) => {
                  const id = String(info.node.key);
                  setParams({ departmentId: id }, { replace: true });
                }}
              />
            ) : (
              <Empty
                image={Empty.PRESENTED_IMAGE_SIMPLE}
                description="暂无部门"
              />
            )}
          </ProCard>
        </div>
        <div data-inactive={!selected && !selectedId}>
          {selected && (
            <Button
              className="directory-switch"
              onClick={() => setParams({}, { replace: true })}
            >
              返回部门列表
            </Button>
          )}
          {selected ? (
            <ProCard
              key={selected.id}
              title={selected.displayName}
              extra={
                <Space wrap>
                  {access.canCreateOrganizationUnits && (
                    <ModalForm
                      key={`child-${selected.id}`}
                      title={`添加子部门 - ${selected?.displayName}`}
                      trigger={<Button>添加子部门</Button>}
                      modalProps={{ destroyOnHidden: true }}
                      onFinish={async (values) => {
                        await createOrganizationUnit({
                          displayName: values.displayName,
                          parentId: selected?.id,
                        });
                        message.success('已添加子部门');
                        await load();
                        return true;
                      }}
                    >
                      <DepartmentNameField />
                    </ModalForm>
                  )}
                  {departmentActions.length > 0 && (
                    <Dropdown
                      menu={{ items: departmentActions }}
                      trigger={['click']}
                    >
                      <Button>更多</Button>
                    </Dropdown>
                  )}
                </Space>
              }
            >
              <DepartmentAssignments selected={selected} />
            </ProCard>
          ) : (
            <ProCard>
              <Empty
                image={Empty.PRESENTED_IMAGE_SIMPLE}
                description={
                  selectedId && !loading && !loadFailed
                    ? '部门不存在或已删除，请重新选择'
                    : '请选择部门，查看和维护成员'
                }
              />
            </ProCard>
          )}
        </div>
      </div>
      {selected &&
        access.canDeleteOrganizationUnits &&
        deleteTarget === selected.id && (
          <Modal
            open
            title={`确认删除部门「${selected.displayName}」？`}
            okText="删除"
            cancelText="取消"
            okButtonProps={{ danger: true }}
            confirmLoading={deleting}
            onCancel={() => setDeleteTarget(undefined)}
            onOk={async () => {
              if (deleting) return;
              setDeleting(true);
              try {
                await deleteOrganizationUnit(selected.id);
                message.success('已删除');
                setParams({}, { replace: true });
                await load();
              } catch (error) {
                if (isNotFound(error)) {
                  message.warning('部门不存在或已删除，正在刷新列表');
                  setDeleteTarget(undefined);
                  await load();
                }
              } finally {
                setDeleting(false);
              }
            }}
          />
        )}
      {selected && access.canUpdateOrganizationUnits ? (
        <ModalForm
          key={`rename-${selected.id}-${selected?.displayName}`}
          title="重命名部门"
          open={renameModalOpen}
          onOpenChange={setRenameModalOpen}
          initialValues={{ displayName: selected?.displayName }}
          modalProps={{ destroyOnHidden: true }}
          onFinish={async (values) => {
            await updateOrganizationUnit(selected?.id, {
              displayName: values.displayName,
            });
            message.success('已更新');
            setRenameModalOpen(false);
            await load();
            return true;
          }}
        >
          <DepartmentNameField />
        </ModalForm>
      ) : null}
      {selected && access.canUpdateOrganizationUnits ? (
        <ModalForm
          key={`move-${selected.id}`}
          title={`移动部门 - ${selected?.displayName}`}
          open={moveModalOpen}
          onOpenChange={setMoveModalOpen}
          modalProps={{ destroyOnHidden: true }}
          onFinish={async (values) => {
            const target = values.targetParentId || null;
            if (target && !movable?.ids.has(target)) {
              message.error('上级部门已变化，请重新选择。');
              return false;
            }
            await moveOrganizationUnit(selected.id, target);
            message.success('已移动');
            setMoveModalOpen(false);
            await load();
            return true;
          }}
        >
          <ProFormTreeSelect
            name="targetParentId"
            label="上级部门"
            allowClear
            placeholder="留空则作为根部门"
            fieldProps={{
              treeData: movable?.treeData,
              treeDefaultExpandAll: true,
              style: { width: '100%' },
              treeTitleRender: (node) =>
                `${node.title}${node.key === selected.parentId ? '（当前）' : ''}`,
            }}
          />
        </ModalForm>
      ) : null}
    </PageContainer>
  );
};

function DepartmentAssignments({
  selected,
}: {
  selected: OrganizationUnitDto;
}) {
  const access = useAccess();
  const { message } = App.useApp();
  const paths = useMenuPaths();
  const [usage, setUsage] = useState<OrgRole>();
  const canViewStaff =
    access.canManageUsers && paths.has('/administration/identity/users');
  const canViewUsage =
    access.canManageRoles &&
    access.canManageUsers &&
    paths.has('/administration/identity/roles');
  const membersColumns: ProColumns<OrgMember>[] = [
    {
      sorter: true,
      title: '昵称',
      dataIndex: 'nickname',
      render: (_, record: OrgMember) =>
        canViewStaff ? (
          <Link to={`/administration/identity/users?employeeId=${record.id}`}>
            {userDisplayName(record)}
          </Link>
        ) : (
          userDisplayName(record)
        ),
    },
    {
      sorter: Boolean(access.canViewEmployeeContact),
      search: access.canViewEmployeeContact ? undefined : false,
      title: '邮箱',
      dataIndex: 'email',
    },
    ...(access.canManageOrganizationUnitMembers
      ? [
          {
            fixed: 'right' as const,
            width: 64,
            title: '操作',
            valueType: 'option',
            render: (_, record) =>
              record.canManageDepartments && (
                <Popconfirm
                  title="确认将该成员移出本部门？"
                  description={userOptionLabel(record)}
                  onConfirm={async () => {
                    try {
                      await removeOrganizationUnitMember(
                        selected.id,
                        record.id,
                      );
                      message.success('已移除');
                    } catch (error) {
                      if (isNotFound(error))
                        message.warning('员工已移出部门或超出管理范围。');
                    } finally {
                      membersGrid.refresh();
                    }
                  }}
                >
                  <Button
                    type="link"
                    size="small"
                    style={{ paddingInline: 0 }}
                    danger
                  >
                    移除
                  </Button>
                </Popconfirm>
              ),
          } as ProColumns<OrgMember>,
        ]
      : []),
  ];
  const membersGrid = useProQuery<OrgMember>(
    (input, signal) => queryOrganizationMembers(selected.id, input, signal),
    {
      name: '部门成员',
      enabled: Boolean(access.canManageUsers),
      remember: true,
      columns: membersColumns,
      scope: selected.id,
    },
  );
  useEmployeeDirectoryRefresh(
    access.canManageUsers ? membersGrid.refresh : undefined,
  );
  const rolesColumns: ProColumns<OrgRole>[] = [
    {
      sorter: true,
      title: '角色名称',
      dataIndex: 'name',
      render: (_, role) =>
        canViewUsage ? (
          <Button type="link" size="small" onClick={() => setUsage(role)}>
            {role.name}
          </Button>
        ) : (
          role.name
        ),
    },
    ...(access.canManageOrganizationUnitRoles
      ? [
          {
            fixed: 'right' as const,
            width: 64,
            title: '操作',
            valueType: 'option',
            render: (_, record) => (
              <Popconfirm
                title="确认移除该部门统一角色？"
                description="移除后，成员不再通过本部门获得该角色。"
                onConfirm={async () => {
                  await removeOrganizationUnitRole(selected.id, record.id);
                  message.success('已移除');
                  rolesGrid.refresh();
                }}
              >
                <Button
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  danger
                >
                  移除
                </Button>
              </Popconfirm>
            ),
          } as ProColumns,
        ]
      : []),
  ];
  const rolesGrid = useProQuery<OrgRole>(
    (input, signal) => queryOrganizationRoles(selected.id, input, signal),
    {
      name: '部门角色',
      remember: true,
      columns: rolesColumns,
      scope: selected.id,
    },
  );

  return (
    <>
      {access.canManageUsers ? (
        <>
          <strong>部门成员</strong>
          <div className="admin-table-toolbar">
            {membersGrid.searchBox}
            {access.canManageOrganizationUnitMembers && (
              <ModalForm<{ userIds: string[] }>
                title={`添加成员 - ${selected.displayName}`}
                trigger={<Button type="primary">添加成员</Button>}
                modalProps={{ destroyOnHidden: true }}
                scrollToFirstError={{ focus: true }}
                onFinish={async (values) => {
                  try {
                    await addOrganizationUnitMembers(
                      selected.id,
                      values.userIds,
                    );
                  } catch (error) {
                    if (isNotFound(error))
                      message.error('员工不存在或已超出管理范围，请重新选择。');
                    return false;
                  }
                  message.success('已添加');
                  membersGrid.refresh();
                  return true;
                }}
              >
                <ProFormSelect
                  name="userIds"
                  label="用户"
                  extra="只能添加有权管理其部门归属的员工。任一员工超出范围时，整批不会添加。"
                  mode="multiple"
                  rules={[{ required: true, message: '请选择用户' }]}
                  showSearch
                  debounceTime={300}
                  request={async ({ keyWords }) => {
                    const result = await searchUserOptions(keyWords, 100);
                    return (result.items || []).map((item) => ({
                      ...userOption(item),
                      disabled: !item.canManageDepartments,
                    }));
                  }}
                />
              </ModalForm>
            )}
          </div>
          <ProTable<OrgMember>
            {...listDefaults}
            aria-label="部门成员"
            rowKey="id"
            columns={membersColumns}
            pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
            {...membersGrid.queryProps}
          />
        </>
      ) : (
        <p>查看和维护部门成员需要员工查询权限。</p>
      )}

      <Collapse
        destroyOnHidden
        items={[
          {
            key: 'roles',
            label: '统一角色（可选）',
            children: (
              <>
                <p>本部门所有成员自动获得这些角色。</p>

                <strong>{'已配置角色'}</strong>
                <div className="admin-table-toolbar">
                  {rolesGrid.searchBox}
                  {access.canManageOrganizationUnitRoles && (
                    <ModalForm<{
                      roleIds?: string[];
                      roleIdsText?: string;
                    }>
                      key={access.canManageRoles ? 'choose-roles' : 'role-ids'}
                      title={`配置部门统一角色 - ${selected.displayName}`}
                      trigger={<Button>添加角色</Button>}
                      modalProps={{ destroyOnHidden: true }}
                      scrollToFirstError={{ focus: true }}
                      onFinish={async (values) => {
                        const ids = access.canManageRoles
                          ? (values.roleIds ?? [])
                          : parseIdentifierList(values.roleIdsText);
                        try {
                          await addOrganizationUnitRoles(selected.id, ids);
                        } catch (error) {
                          if (!isNotFound(error)) throw error;
                          message.error('找不到指定角色，请核对角色 ID。');
                          return false;
                        }
                        message.success('已添加');
                        rolesGrid.refresh();
                        return true;
                      }}
                    >
                      <p>角色将授予本部门所有成员。</p>
                      {access.canManageRoles ? (
                        <ProFormSelect
                          name="roleIds"
                          label="角色"
                          mode="multiple"
                          rules={[
                            {
                              required: true,
                              message: '请选择角色',
                            },
                          ]}
                          request={async () => {
                            const result = await getAllRoles();
                            return (result.items || []).map((item) => ({
                              label: item.name,
                              value: item.id,
                            }));
                          }}
                        />
                      ) : (
                        <IdentifierListField
                          name="roleIdsText"
                          label="角色 ID"
                        />
                      )}
                    </ModalForm>
                  )}
                </div>
                <ProTable<OrgRole>
                  {...listDefaults}
                  aria-label="部门角色"
                  rowKey="id"
                  columns={rolesColumns}
                  pagination={{
                    ...listDefaults.pagination,
                    defaultPageSize: 10,
                  }}
                  {...rolesGrid.queryProps}
                />
              </>
            ),
          },
        ]}
      />
      {usage && canViewUsage && (
        <RoleUsersDrawer
          key={usage.id}
          role={usage}
          onClose={() => setUsage(undefined)}
        />
      )}
    </>
  );
}

const DepartmentNameField = () => (
  <ProFormText
    name="displayName"
    label="部门名称"
    rules={[{ required: true, message: '请输入部门名称' }]}
  />
);

type DepartmentNode = {
  key: string;
  value: string;
  title: string;
  children: DepartmentNode[];
};

function departmentTree(units: OrganizationUnitDto[], excludeId?: string) {
  const children = new Map<string, OrganizationUnitDto[]>();
  for (const unit of units) {
    if (unit.id === excludeId) continue;
    const parent = unit.parentId ?? '';
    const siblings = children.get(parent);
    if (siblings) siblings.push(unit);
    else children.set(parent, [unit]);
  }
  const ids = new Set<string>();
  function nodes(parent: string): DepartmentNode[] {
    return (children.get(parent) ?? []).map(({ id, displayName }) => {
      ids.add(id);
      return { key: id, value: id, title: displayName, children: nodes(id) };
    });
  }
  return { treeData: nodes(''), ids };
}

export default OrganizationUnitsPage;
