import { Link, useAccess } from '@umijs/max';
import { pageBreadcrumb } from '@/components/PageHelp';

export type IdentityOrgHelpPage = 'org' | 'roles' | 'users';

const INTRO: Record<IdentityOrgHelpPage, string> = {
  org: '维护部门和成员。需要批量授权时，可设置部门角色。',
  roles: '管理宿主或当前租户的角色，按岗位为财务人员和后台操作员授权。',
  users:
    '核实员工身份后开通后台，再按岗位分配角色。前台会员在「业务中心」中维护。',
};

const HELP: Record<IdentityOrgHelpPage, string> = {
  org: '员工可以加入多个部门。「部门统一角色」会授予该部门所有成员，适合批量分配相同权限。',
  roles:
    '在「菜单权限」中按岗位授权，再把角色分给员工或部门。内置管理员权限由系统维护。撤销权限后，请检查该员工是否还有其他角色或个人授权。',
  users:
    '平台管理员用 superadmin 登录，租户管理员用 admin 登录。可在「更多」查看会话和登录记录。撤销后台准入会保留角色，重新开通前请核对。',
};

function IdentityOrgHelp({ page }: { page: IdentityOrgHelpPage }) {
  const access = useAccess();
  return (
    <>
      {HELP[page]}
      {page === 'roles' &&
        access.canManageRoleDataScopes &&
        access.canManageRoles && (
          <p>
            在「更多 →
            数据范围」分别设置员工名单和业务范围。业务数据接入方式可查看
            <Link to="/biz-template/data-scope">业务数据范围扩展</Link>。
          </p>
        )}
    </>
  );
}

export function identityOrgHelpHeader(
  page: IdentityOrgHelpPage,
  label: string,
) {
  return {
    title: false as const,
    content: INTRO[page],
    breadcrumb: pageBreadcrumb(
      '员工与权限',
      label,
      <IdentityOrgHelp page={page} />,
    ),
  };
}
