import { Link, useAccess } from '@umijs/max';
import { Alert, Descriptions, Space } from 'antd';
import { useEffect, useState } from 'react';
import {
  type EmployeeDepartmentDto,
  getEmployeeDepartments,
  getUserDirectRoleNames,
  type IdentityUserGridRowDto,
} from '@/abp/identity';
import { useMenuPaths } from '@/hooks/useMenuPaths';
import { formatForDisplay } from '@/utils/time';

export function LoginStatus({ user }: { user: IdentityUserGridRowDto }) {
  const { canViewEmployeeSecurity } = useAccess();
  const blockers = [
    !user.isActive && '账号已停用',
    canViewEmployeeSecurity &&
      user.canViewSecurity &&
      user.isLocked &&
      '账号已冻结',
    user.admission === 'revoked' && '已撤销后台准入',
    user.admission === 'pending' && '任职待核实，尚未开通后台',
  ].filter(Boolean);
  return (
    <Alert
      type={blockers.length ? 'warning' : 'success'}
      showIcon
      title={
        blockers.length
          ? `无法登录后台，${blockers.join('、')}`
          : '账号已启用，后台准入已开通'
      }
      style={{ marginBottom: 16 }}
    />
  );
}

function yesNo(value: boolean | null) {
  return value == null ? '未提供' : value ? '是' : '否';
}

export default function EmployeeDetails({
  user,
}: {
  user: IdentityUserGridRowDto;
}) {
  const access = useAccess();
  const paths = useMenuPaths();
  const showDepartments =
    access.canUpdateUsers &&
    user.canUpdate &&
    user.canManageDepartments &&
    access.canManageOrganizationUnits &&
    access.canManageOrganizationUnitMembers;
  const showRoles =
    access.canUpdateUsers &&
    user.canUpdate &&
    access.canManageUserRoles &&
    user.canManageRoles;
  const [departments, setDepartments] = useState<
    EmployeeDepartmentDto[] | null
  >();
  const [roles, setRoles] = useState<string[] | null>();
  useEffect(() => {
    let active = true;
    if (showDepartments) {
      setDepartments(undefined);
      getEmployeeDepartments(user.id)
        .then((units) => {
          if (active) setDepartments(units.filter((unit) => unit.isMember));
        })
        .catch(() => {
          if (active) setDepartments(null);
        });
    }
    if (showRoles) {
      setRoles(undefined);
      getUserDirectRoleNames(user.id)
        .then((result) => {
          if (active) setRoles(result.items);
        })
        .catch(() => {
          if (active) setRoles(null);
        });
    }
    return () => {
      active = false;
    };
  }, [showDepartments, showRoles, user]);
  const path = '/administration/identity/organization-units';
  return (
    <>
      <LoginStatus user={user} />
      <Descriptions size="small" column={1} bordered>
        {user.userName && (
          <Descriptions.Item label="登录名">{user.userName}</Descriptions.Item>
        )}
        <Descriptions.Item label="邮箱">
          {user.email || '未填写'}
        </Descriptions.Item>
        <Descriptions.Item label="手机号">
          {user.phoneNumber || '未填写'}
        </Descriptions.Item>
        {access.canExportUsers && (
          <Descriptions.Item label="名单导出">
            {user.canExport ? '可按筛选条件导出' : '不在可导出范围内'}
          </Descriptions.Item>
        )}
        <Descriptions.Item label="直接授予">
          {!showRoles
            ? '无权核实'
            : roles === null
              ? '加载失败'
              : roles
                ? roles.join('、') || '无直接角色'
                : '加载中…'}
        </Descriptions.Item>
        <Descriptions.Item label="部门与继承角色">
          {!showDepartments ? (
            '无权核实'
          ) : departments === null ? (
            '加载失败'
          ) : !departments ? (
            '加载中…'
          ) : departments.length ? (
            <Space orientation="vertical">
              {departments.map((unit) => (
                <span key={unit.id}>
                  {paths.has(path) ? (
                    <Link to={`${path}?departmentId=${unit.id}`}>
                      {unit.displayName}
                    </Link>
                  ) : (
                    unit.displayName
                  )}
                  {` · ${unit.roleNames.join('、') || '无统一角色'}`}
                </span>
              ))}
            </Space>
          ) : (
            '未加入部门'
          )}
        </Descriptions.Item>
      </Descriptions>
      {access.canViewEmployeeSecurity && user.canViewSecurity && (
        <Descriptions
          title="安全信息"
          style={{ marginTop: 20 }}
          size="small"
          column={1}
          bordered
        >
          <Descriptions.Item label="邮箱已确认">
            {yesNo(user.emailConfirmed)}
          </Descriptions.Item>
          <Descriptions.Item label="手机号已确认">
            {yesNo(user.phoneNumberConfirmed)}
          </Descriptions.Item>
          <Descriptions.Item label="双因素">
            {yesNo(user.twoFactorEnabled)}
          </Descriptions.Item>
          <Descriptions.Item label="允许登录失败锁定">
            {yesNo(user.lockoutEnabled)}
          </Descriptions.Item>
          <Descriptions.Item label="登录失败次数">
            {user.accessFailedCount ?? '未提供'}
          </Descriptions.Item>
          <Descriptions.Item label="冻结">
            {yesNo(user.isLocked)}
          </Descriptions.Item>
          {user.isLocked && user.lockoutEnd && (
            <Descriptions.Item label="冻结截止时间">
              {formatForDisplay(user.lockoutEnd)}
            </Descriptions.Item>
          )}
          <Descriptions.Item label="上次修改密码">
            {user.lastPasswordChangeTime
              ? formatForDisplay(user.lastPasswordChangeTime)
              : '暂无记录'}
          </Descriptions.Item>
        </Descriptions>
      )}
    </>
  );
}
