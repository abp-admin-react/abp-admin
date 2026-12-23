import { DownOutlined } from '@ant-design/icons';
import { Link, useAccess, useModel } from '@umijs/max';
import {
  App,
  Button,
  Dropdown,
  type MenuProps,
  type ModalFuncProps,
  Space,
} from 'antd';
import { impersonateUser } from '@/abp/account';
import {
  changeEmployeeAccess,
  deleteUser,
  type IdentityUserGridRowDto,
  lockUser,
  requireChangePasswordOnNextLogin,
  setUserTwoFactorEnabled,
  unlockUser,
} from '@/abp/identity';
import { applyImpersonatedTokens } from '@/abp/oidc';
import { userOptionLabel } from '@/abp/userNickname';

type Target = (user: IdentityUserGridRowDto) => void;
type Props = {
  record: IdentityUserGridRowDto;
  confirm: (options: ModalFuncProps) => void;
  onEdit: Target;
  onPermissions: Target;
  onClaims: Target;
  onActivity?: Target;
  compact?: boolean;
  canOpenMember: boolean;
  onReload: () => void;
};

export default function UserRowActions({
  record,
  confirm,
  onEdit,
  onPermissions,
  onClaims,
  onActivity,
  compact,
  canOpenMember,
  onReload,
}: Props) {
  const access = useAccess();
  const { initialState } = useModel('@@initialState');
  const currentUserId = initialState?.currentUser?.userid;
  const { message } = App.useApp();
  const accountLabel = userOptionLabel(record);
  const isSelf = record.id === currentUserId;
  const canEdit =
    access.canUpdateUsers && record.canUpdate && !record.isBuiltIn;
  const items: MenuProps['items'] = [];
  if (compact && canEdit) {
    items.push({ key: 'edit', label: '编辑', onClick: () => onEdit(record) });
  }
  if (compact && onActivity) {
    items.push({
      key: 'activity',
      label: '登录与安全',
      onClick: () => onActivity(record),
    });
  }
  if (canOpenMember && record.memberId) {
    items.push({
      key: 'member',
      label: (
        <Link
          to={`/administration/members?memberId=${encodeURIComponent(record.memberId)}`}
        >
          查看关联会员
        </Link>
      ),
    });
  }
  if (
    canEdit &&
    access.canManageEmployeeAccess &&
    record.canManageAccess &&
    !isSelf
  ) {
    const enabled = record.admission === 'enabled';
    const label = enabled ? '撤销后台准入' : '开通后台准入';
    items.push({
      key: 'admission',
      label,
      danger: enabled,
      onClick: () =>
        confirm({
          title: `${label}？`,
          content: (
            <>
              <p>{accountLabel}</p>
              {enabled
                ? '当前员工会话将失效，已有角色和会员账号均保留。'
                : '请先核实任职情况和已有授权。开通后，启用且未冻结的账号可以登录后台，已有授权将继续生效。'}
            </>
          ),
          okText: label,
          okButtonProps: { danger: enabled },
          onOk: async () => {
            await changeEmployeeAccess(record.id, {
              enabled: !enabled,
              expectedVersion: record.employeeVersion,
            });
            message.success(enabled ? '已撤销后台准入' : '已开通后台准入');
            onReload();
          },
        }),
    });
  }
  if (access.canManageUserPermissions && record.canManagePermissions) {
    items.push({
      key: 'permissions',
      type: 'group',
      label: '通常通过角色授权',
      children: [
        {
          key: 'extra-permissions',
          label: '额外权限',
          onClick: () => onPermissions(record),
        },
      ],
    });
  }
  if (canEdit && access.canManageClaimTypes) {
    items.push({
      key: 'claims',
      label: '身份属性',
      onClick: () => onClaims(record),
    });
  }
  const danger: MenuProps['items'] = [];
  if (
    !isSelf &&
    !record.isBuiltIn &&
    access.canImpersonateUsers &&
    record.canImpersonate &&
    record.admission === 'enabled'
  ) {
    danger.push({
      key: 'impersonate',
      label: '模拟此用户',
      onClick: () =>
        confirm({
          title: `确认以用户「${accountLabel}」的身份登录？`,
          content: '您将以该用户的身份进入系统，可随时通过顶部提示条返回。',
          onOk: async () => {
            const result = await impersonateUser(record.id);
            await applyImpersonatedTokens(result);
            message.success('已切换到模拟身份');
            window.location.reload();
          },
        }),
    });
  }
  if (
    !isSelf &&
    !record.isBuiltIn &&
    access.canDeleteUsers &&
    record.canDelete
  ) {
    danger.push({
      key: 'delete',
      label: '删除用户',
      danger: true,
      onClick: () =>
        confirm({
          title: '确认删除该用户？',
          content: accountLabel,
          onOk: async () => {
            await deleteUser(record.id);
            message.success('已删除');
            onReload();
          },
        }),
    });
  }
  if (danger.length)
    items.push({
      key: 'danger',
      type: 'group',
      label: '危险操作',
      children: danger,
    });
  return (
    <Space wrap size={8} className="identity-user-actions">
      {record.isBuiltIn && (!compact || !items.length) && <span>系统维护</span>}
      {canEdit && !compact && (
        <Button type="link" size="small" onClick={() => onEdit(record)}>
          编辑
        </Button>
      )}
      {onActivity && !compact && (
        <Button type="link" size="small" onClick={() => onActivity(record)}>
          登录与安全
        </Button>
      )}
      {!!items.length && (
        <Dropdown menu={{ items }} trigger={['click']}>
          <Button type="link" size="small">
            更多 <DownOutlined />
          </Button>
        </Dropdown>
      )}
    </Space>
  );
}

export function EmployeeSecurityActions({
  record,
  confirm,
  onReset,
  onReload,
}: Pick<Props, 'record' | 'confirm' | 'onReload'> & { onReset: Target }) {
  const access = useAccess();
  const { initialState } = useModel('@@initialState');
  const { message } = App.useApp();
  const self = record.id === initialState?.currentUser?.userid;
  if (
    !access.canUpdateUsers ||
    !record.canUpdate ||
    !access.canViewEmployeeSecurity ||
    !record.canViewSecurity ||
    (record.isBuiltIn && (!record.isLocked || self))
  )
    return null;

  const label = userOptionLabel(record);
  const lockLabel = record.isBuiltIn
    ? '解冻管理员'
    : record.isLocked
      ? '解冻'
      : '冻结';
  const factor = record.twoFactorEnabled;
  return (
    <Space wrap style={{ marginBottom: 16 }}>
      {!record.isBuiltIn && (
        <Button onClick={() => onReset(record)}>重置密码</Button>
      )}
      {!self && !record.isBuiltIn && (
        <>
          <Button
            onClick={() =>
              confirm({
                title: '确认要求该用户下次登录时修改密码？',
                content: label,
                onOk: async () => {
                  await requireChangePasswordOnNextLogin(record.id);
                  message.success('已设置，该用户下次登录时将被要求修改密码');
                },
              })
            }
          >
            要求改密
          </Button>
          <Button
            disabled={factor == null}
            onClick={() =>
              confirm({
                title: `确认${factor ? '禁用' : '启用'}「${label}」的双因素认证？`,
                content: factor
                  ? '禁用后该用户登录将不再需要第二因子。'
                  : '启用前请确认该用户至少有一个已确认的邮箱或手机号，否则登录时无法接收验证码。',
                onOk: async () => {
                  await setUserTwoFactorEnabled(record.id, !factor);
                  message.success(
                    factor ? '已禁用双因素认证' : '已启用双因素认证',
                  );
                  onReload();
                },
              })
            }
          >
            {factor == null
              ? '双因素（状态未知）'
              : factor
                ? '禁用双因素'
                : '启用双因素'}
          </Button>
        </>
      )}
      {!self && record.isLocked != null && (
        <Button
          danger={!record.isLocked}
          onClick={() =>
            confirm({
              title: `确认${lockLabel}「${label}」？`,
              content: record.isLocked
                ? '解除冻结后，仍需账号启用并拥有后台准入才能登录。'
                : '阻止此员工重新登录，保留准入和角色。需要立即中断已有会话时，请另行下线。',
              okText: lockLabel,
              okButtonProps: { danger: !record.isLocked },
              onOk: async () => {
                if (record.isLocked) await unlockUser(record.id);
                else await lockUser(record.id);
                message.success(record.isLocked ? '已解冻' : '已冻结');
                onReload();
              },
            })
          }
        >
          {lockLabel}
        </Button>
      )}
    </Space>
  );
}
