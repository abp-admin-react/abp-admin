import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { Link, useAccess } from '@umijs/max';
import { Collapse, Drawer, Flex, Tag, Typography } from 'antd';
import type React from 'react';
import { useState } from 'react';
import {
  type IdentityRoleDto,
  type RoleHolderDto,
  type RoleUsageDto,
  type RoleUserDto,
  queryRoleUsage,
  queryRoleUsers,
} from '@/abp/identity';
import { userDisplayName } from '@/abp/userNickname';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';
import { useMenuPaths } from '@/hooks/useMenuPaths';

type RoleUsersDrawerProps = {
  role: Pick<IdentityRoleDto, 'id' | 'name'>;
  onClose: () => void;
};

function isLocked(user: RoleUserDto) {
  return !!user.lockoutEnd && new Date(user.lockoutEnd).getTime() > Date.now();
}

const RoleUsersDrawer: React.FC<RoleUsersDrawerProps> = ({ role, onClose }) => {
  const access = useAccess();
  if (!access.canManageUsers) return null;
  const canCheckUsage = access.canManageOrganizationUnits;
  return (
    <Drawer
      title={`${canCheckUsage ? '使用情况' : '直接成员'} · ${role.name}`}
      open
      onClose={onClose}
      size={720}
    >
      {canCheckUsage ? (
        <RoleHolders roleId={role.id} />
      ) : (
        <DirectMembers roleId={role.id} />
      )}
    </Drawer>
  );
};

function RoleHolders({ roleId }: { roleId: string }) {
  const paths = useMenuPaths();
  const [usage, setUsage] =
    useState<
      Pick<RoleUsageDto, 'directCount' | 'holderCount' | 'departments'>
    >();
  const departments = new Map(
    usage?.departments.map((item) => [item.id, item.displayName]),
  );
  const department = (id: string) => {
    const name = departments.get(id) ?? id.slice(0, 8);
    const path = '/administration/identity/organization-units';
    return paths.has(path) ? (
      <Link key={id} to={`${path}?departmentId=${id}`}>
        {name}
      </Link>
    ) : (
      <span key={id}>{name}</span>
    );
  };
  const employeePath = '/administration/identity/users';
  const columns: ProColumns<RoleHolderDto>[] = [
    {
      title: '员工',
      dataIndex: 'displayName',
      sorter: true,
      render: (_, row) => {
        const label = row.displayName || row.id.slice(0, 8);
        return paths.has(employeePath) ? (
          <Link to={`${employeePath}?employeeId=${row.id}`}>{label}</Link>
        ) : (
          label
        );
      },
    },
    {
      title: '授予来源',
      search: false,
      render: (_, row) => (
        <Flex gap={8} align="center" wrap>
          {row.isDirect && <Tag>直接授予</Tag>}
          {row.departmentIds.map(department)}
        </Flex>
      ),
    },
  ];
  const grid = useProQuery<RoleHolderDto>(
    async (input, signal) => {
      try {
        const result = await queryRoleUsage(roleId, input, signal);
        const { directCount, holderCount, departments } = result;
        if (!signal.aborted)
          setUsage({ directCount, holderCount, departments });
        return result;
      } catch (error) {
        if (!signal.aborted) setUsage(undefined);
        throw error;
      }
    },
    {
      name: '角色持有人',
      scope: roleId,
      remember: true,
      columns,
      search: { placeholder: '搜索员工昵称或 ID' },
    },
  );
  useEmployeeDirectoryRefresh(grid.refresh);

  return (
    <>
      {usage && (
        <>
          <Flex wrap gap={20} align="center">
            <strong>可见员工中有 {usage.holderCount} 人持有</strong>
            <span>直接授予 {usage.directCount} 人</span>
            <span>使用部门 {departments.size} 个</span>
          </Flex>
          <Typography.Paragraph type="secondary">
            同一人只计一次，含未开通后台或已停用的账号。筛选仅影响下方名单。
          </Typography.Paragraph>
          {departments.size > 0 && (
            <Collapse
              size="small"
              ghost
              items={[
                {
                  key: 'departments',
                  label: '查看全部使用部门',
                  children: (
                    <Flex gap={12} wrap>
                      {[...departments.keys()].map(department)}
                    </Flex>
                  ),
                },
              ]}
            />
          )}
        </>
      )}
      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<RoleHolderDto>
        {...listDefaults}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        aria-label="角色持有人"
        rowKey="id"
        columns={columns}
        {...grid.queryProps}
      />
    </>
  );
}

function DirectMembers({ roleId }: { roleId: string }) {
  const access = useAccess();
  const columns: ProColumns<RoleUserDto>[] = [
    {
      sorter: true,
      title: '昵称',
      dataIndex: 'nickname',
      width: 180,
      render: (_, record) => userDisplayName(record),
    },
    { sorter: true, title: '姓名', dataIndex: 'name', width: 120 },
    {
      sorter: Boolean(access.canViewEmployeeContact),
      search: access.canViewEmployeeContact ? undefined : false,
      title: '邮箱',
      dataIndex: 'email',
      ellipsis: true,
    },
    {
      sorter: true,
      title: '状态',
      dataIndex: 'isActive',
      width: 90,
      render: (_, record) =>
        !record.isActive ? (
          <Tag>禁用</Tag>
        ) : access.canViewEmployeeSecurity && isLocked(record) ? (
          <Tag color="orange">已锁定</Tag>
        ) : (
          <Tag color="green">启用</Tag>
        ),
    },
    {
      sorter: true,
      title: '账号创建时间',
      dataIndex: 'creationTime',
      width: 170,
      render: (_, row) => new Date(row.creationTime).toLocaleString(),
    },
  ];

  const grid = useProQuery<RoleUserDto>(
    (input, signal) => queryRoleUsers(roleId, input, signal),
    {
      name: '角色直接成员',
      columns,
      kinds: {
        isActive: 'boolean',
        creationTime: 'date',
      },
    },
  );
  useEmployeeDirectoryRefresh(grid.refresh);

  return (
    <>
      <p>当前权限只能核对直接成员，无法核实部门继承和全部持有者人数。</p>
      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<RoleUserDto>
        {...listDefaults}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        aria-label="角色直接成员"
        rowKey="id"
        columns={columns}
        {...grid.queryProps}
      />
    </>
  );
}

export default RoleUsersDrawer;
