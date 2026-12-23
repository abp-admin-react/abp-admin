import {
  ModalForm,
  type ProFormInstance,
  ProFormSelect,
  ProFormSwitch,
  ProFormText,
  ProFormTreeSelect,
} from '@ant-design/pro-components';
import { App, Collapse } from 'antd';
import type React from 'react';
import { useId, useRef, useState } from 'react';
import {
  createUserByNickname,
  type EmployeeDepartmentDto,
  getEmployeeDepartments,
  getUserDirectRoleNames,
  getUserEffectiveRoleNames,
  type IdentityRoleDto,
  type IdentityUserDto,
  type IdentityUserGridRowDto,
  resetUserPassword,
  updateUser,
} from '@/abp/identity';
import { getNickname, userOptionLabel } from '@/abp/userNickname';
import {
  NicknameAndEmailFields,
  showAccountFieldErrors,
} from '@/components/NicknameAndEmailFields';
import { type AbpValidationError, isNotFound } from '@/requestErrorConfig';
import {
  adminRoleLabel,
  isBuiltInAdmin,
} from '../../roles/components/rolePresentation';

const PASSWORD_LENGTH = 16;
const PASSWORD_CHARSETS = [
  'abcdefghijkmnopqrstuvwxyz',
  'ABCDEFGHJKLMNPQRSTUVWXYZ',
  '23456789',
  '!@#$%^&*-_=+',
];

export const generateRandomPassword = (): string => {
  const randoms = new Uint32Array(PASSWORD_LENGTH * 2);
  crypto.getRandomValues(randoms);
  const pool = PASSWORD_CHARSETS.join('');
  const chars = PASSWORD_CHARSETS.map(
    (set, index) => set[randoms[index] % set.length],
  );
  for (let i = PASSWORD_CHARSETS.length; i < PASSWORD_LENGTH; i++) {
    chars.push(pool[randoms[i] % pool.length]);
  }
  for (let i = chars.length - 1; i > 0; i--) {
    const j = randoms[PASSWORD_LENGTH + i] % (i + 1);
    [chars[i], chars[j]] = [chars[j], chars[i]];
  }
  return chars.join('');
};

export const fillRandomPassword = (form?: ProFormInstance) => {
  form?.setFieldsValue({ password: generateRandomPassword() });
};

export const ResetPasswordForm: React.FC<{
  record: IdentityUserGridRowDto;
  canViewContact: boolean;
  onSuccess: () => void;
  onClose?: () => void;
}> = ({ record, canViewContact, onSuccess, onClose }) => {
  const { message } = App.useApp();
  const formRef = useRef<ProFormInstance>(undefined);
  return (
    <ModalForm<{ password: string }>
      title={`重置密码 - ${userOptionLabel(record)}`}
      trigger={!onClose ? <a>重置密码</a> : undefined}
      open={onClose ? true : undefined}
      onOpenChange={(open) => {
        if (!open) onClose?.();
      }}
      formRef={formRef}
      modalProps={{ destroyOnHidden: true }}
      width={420}
      onFinish={async (values) => {
        try {
          await resetUserPassword(record, values.password, canViewContact);
        } catch (error) {
          if (isNotFound(error)) {
            message.warning('员工不存在或已超出管理范围，请核对最新名单。');
            onSuccess();
            return true;
          }
          throw error;
        }
        message.success('密码已重置');
        onSuccess();
        return true;
      }}
    >
      <ProFormText.Password
        name="password"
        label="新密码"
        rules={[{ required: true, message: '请输入新密码' }]}
        fieldProps={{
          autoComplete: 'new-password',
          addonAfter: (
            <a onClick={() => fillRandomPassword(formRef.current)}>随机密码</a>
          ),
        }}
      />
    </ModalForm>
  );
};

type UserFormValues = {
  nickname?: string;
  email?: string;
  name?: string;
  surname?: string;
  phoneNumber?: string;
  password?: string;
  roleNames?: string[];
  organizationUnitIds?: string[];
  isActive?: boolean;
  lockoutEnabled?: boolean;
};

export const UserForm: React.FC<{
  title: string;
  trigger?: React.ReactElement;
  onClose?: () => void;
  tenantId?: string | null;
  roles: IdentityRoleDto[];
  canManageRoles?: boolean;
  canManageDepartments?: boolean;
  canViewContact?: boolean;
  canEditSecurity?: boolean;
  canOpenAccess?: boolean;
  record?: IdentityUserDto | IdentityUserGridRowDto;
  hideActive?: boolean;
  onSuccess: () => void;
}> = ({
  title,
  trigger,
  onClose,
  roles,
  tenantId,
  canManageRoles = false,
  canManageDepartments = false,
  canViewContact = false,
  canEditSecurity = false,
  canOpenAccess,
  record,
  hideActive,
  onSuccess,
}) => {
  const { message } = App.useApp();
  const formRef = useRef<ProFormInstance<UserFormValues>>(undefined);
  const formKey = useId();
  const loadedRoles = useRef<Set<string> | undefined>(undefined);
  const inheritedRoles = useRef<Set<string>>(new Set());
  const [inheritedList, setInheritedList] = useState<string[]>([]);

  const [departments, setDepartments] = useState<EmployeeDepartmentDto[]>();
  const originalNickname = record && getNickname(record);
  const contactDisabled = !!record && !canViewContact;
  const showLockout =
    canEditSecurity && (!record || record.lockoutEnabled != null);

  function showInheritedRoles(
    names: string[],
    selected?: EmployeeDepartmentDto[],
  ) {
    const direct = new Set(
      [...(loadedRoles.current ?? [])].map((name) => name.toLowerCase()),
    );
    setInheritedList(
      selected
        ? selected
            .filter((unit) => unit.roleNames.length)
            .map(
              (unit) =>
                `${unit.displayName}授予「${unit.roleNames.join('、')}」`,
            )
        : [...new Set(names)],
    );
    inheritedRoles.current = new Set(
      names
        .map((name) => name.toLowerCase())
        .filter((name) => !direct.has(name)),
    );
  }
  function directSelection(names: string[] = []) {
    return names.filter(
      (name) => !inheritedRoles.current.has(name.toLowerCase()),
    );
  }

  const showFieldErrors = (errors: AbpValidationError[]) =>
    showAccountFieldErrors(formRef.current, errors);

  return (
    <ModalForm<UserFormValues>
      formRef={formRef}
      formKey={formKey}
      title={title}
      trigger={trigger}
      open={onClose ? true : undefined}
      onOpenChange={(open) => {
        if (!open) onClose?.();
      }}
      width={560}
      scrollToFirstError={{ focus: true }}
      modalProps={{ destroyOnHidden: true }}
      request={async () => {
        setDepartments(undefined);
        loadedRoles.current = undefined;
        showInheritedRoles([]);
        const [options, direct, effective] = await Promise.all([
          canManageDepartments ? getEmployeeDepartments(record?.id) : undefined,
          canManageRoles && record
            ? getUserDirectRoleNames(record.id)
            : undefined,
          canManageRoles && record && !canManageDepartments
            ? getUserEffectiveRoleNames(record.id)
            : [],
        ]);
        setDepartments(options);
        const selected = options?.filter((unit) => unit.isMember);
        const roleNames = direct?.items ?? [];
        if (canManageRoles) loadedRoles.current = new Set(roleNames);
        const directKeys = new Set(roleNames.map((name) => name.toLowerCase()));
        showInheritedRoles(
          selected?.flatMap((unit) => unit.roleNames) ??
            effective.filter((name) => !directKeys.has(name.toLowerCase())),
          selected,
        );
        return {
          ...record,
          nickname: originalNickname,
          name: record?.name ?? undefined,
          surname: record?.surname ?? undefined,
          phoneNumber: record?.phoneNumber ?? undefined,
          isActive: record?.isActive ?? true,
          lockoutEnabled: record?.lockoutEnabled ?? true,
          roleNames: canManageRoles ? roleNames : undefined,
          organizationUnitIds: selected?.map((unit) => unit.id),
        };
      }}
      onValuesChange={(changed, values) => {
        if (!departments || !('organizationUnitIds' in changed)) return;
        const ids = new Set(values.organizationUnitIds);
        const selected = departments.filter((unit) => ids.has(unit.id));
        showInheritedRoles(
          departments
            .filter((unit) => unit.isMember || ids.has(unit.id))
            .flatMap((unit) => unit.roleNames),
          selected,
        );
        if (canManageRoles && values.roleNames?.length)
          formRef.current?.setFieldValue(
            'roleNames',
            directSelection(values.roleNames),
          );
      }}
      onFinish={async (values: UserFormValues) => {
        const nickname = values.nickname?.trim();
        const email = contactDisabled ? record.email : values.email;
        if (!email) return false;
        if (canManageDepartments && !departments) {
          message.warning('部门信息未加载，请重新打开表单');
          return false;
        }
        const selectedIds = values.organizationUnitIds ?? [];
        const previousIds = departments
          ?.filter((unit) => unit.isMember)
          .map((unit) => unit.id);
        try {
          if (record) {
            const previousRoles = loadedRoles.current;
            // 外部约束：ProForm 清空多选可能返回 undefined。修改风险：不显式提交空 roleNames 数组会保留旧角色。
            const nextRoles = directSelection(values.roleNames);
            const rolesChanged =
              canManageRoles &&
              !!previousRoles &&
              (previousRoles.size !== nextRoles.length ||
                nextRoles.some((name) => !previousRoles.has(name)) ||
                [...previousRoles].some((name) => !nextRoles.includes(name)));
            await updateUser(
              record.id,
              {
                userName: record.userName || record.id,
                ...(nickname && nickname !== originalNickname
                  ? { extraProperties: { Nickname: nickname } }
                  : {}),
                email,
                name: values.name,
                surname: values.surname,
                ...(canViewContact && { phoneNumber: values.phoneNumber }),
                isActive: hideActive
                  ? record.isActive
                  : (values.isActive ?? record.isActive),
                lockoutEnabled:
                  (showLockout ? values.lockoutEnabled : undefined) ??
                  record.lockoutEnabled ??
                  true,
                ...(rolesChanged ? { roleNames: nextRoles } : {}),
                ...(previousIds && {
                  expectedOrganizationUnitIds: previousIds,
                  organizationUnitIds: selectedIds,
                }),
                concurrencyStamp: record.concurrencyStamp,
              },
              showFieldErrors,
            );
          } else {
            if (!nickname || !values.password) {
              return false;
            }
            await createUserByNickname(
              {
                nickname,
                email,
                password: values.password,
                name: values.name,
                surname: values.surname,
                phoneNumber: values.phoneNumber,
                isActive: values.isActive ?? false,
                lockoutEnabled: showLockout
                  ? (values.lockoutEnabled ?? true)
                  : true,
                ...(canManageRoles && {
                  roleNames: directSelection(values.roleNames),
                }),
                ...(canManageDepartments &&
                  selectedIds.length > 0 && {
                    organizationUnitIds: selectedIds,
                  }),
              },
              showFieldErrors,
            );
          }
        } catch (error) {
          if (isNotFound(error)) {
            message.warning(
              '员工或部门已变更，也可能已超出管理范围，请重新核对。',
            );
            if (record) {
              onSuccess();
              return true;
            }
          }
          return false;
        }
        message.success(
          record
            ? '已保存'
            : canOpenAccess
              ? '员工已创建，已开通后台准入'
              : '员工已创建，后台准入待核实',
        );
        onSuccess();
        return true;
      }}
    >
      <NicknameAndEmailFields
        nicknameRequired={!record || !!originalNickname}
        emailMasked={contactDisabled}
      />
      {!record && (
        <ProFormText.Password
          name="password"
          label="密码"
          rules={[{ required: true, message: '请输入密码' }]}
          fieldProps={{ autoComplete: 'new-password' }}
        />
      )}
      {canManageDepartments && (
        <ProFormTreeSelect
          name="organizationUnitIds"
          label="所属部门"
          placeholder="选择已有部门，可多选"
          fieldProps={{
            multiple: true,
            allowClear: true,
            treeDataSimpleMode: true,
            showSearch: { treeNodeFilterProp: 'title' },
            treeData: departments?.map((unit) => ({
              id: unit.id,
              pId: unit.parentId,
              title: unit.displayName,
              value: unit.id,
            })),
          }}
          extra={
            inheritedList.length > 0
              ? `${inheritedList.join('，')}。调离后仅保留其他来源的授权。`
              : undefined
          }
        />
      )}
      {canManageRoles && (
        <ProFormSelect
          name="roleNames"
          label="直接角色"
          mode="multiple"
          placeholder="按需补充岗位角色"
          fieldProps={{ showSearch: { optionFilterProp: 'label' } }}
          options={roles.map((item) => {
            const fromDepartment = inheritedRoles.current.has(
              item.name.toLowerCase(),
            );
            const label = isBuiltInAdmin(item.name)
              ? `${adminRoleLabel(tenantId)}（${item.name}）`
              : item.name;
            return {
              label: fromDepartment ? `${label}（部门授予）` : label,
              value: item.name,
              disabled: fromDepartment,
            };
          })}
          extra={
            !canManageDepartments && inheritedList.length > 0
              ? `「${inheritedList.join('、')}」由部门授予，调离后自动失效。`
              : '直接角色在调离部门后仍然有效。'
          }
        />
      )}
      {!hideActive && (
        <ProFormSwitch
          name="isActive"
          label="启用账号"
          extra={
            record
              ? '后台准入单独管理。停用账号会阻止员工登录，不影响其会员账号。'
              : canOpenAccess
                ? '保存时同时开通后台准入。启用后可登录后台，业务权限由岗位角色决定。'
                : '保存后仍需有权人员核实并开通后台准入，启用账号本身不会开放后台。'
          }
        />
      )}
      <Collapse
        items={[
          {
            key: 'more',
            label: '更多选项',
            forceRender: true,
            children: (
              <>
                <ProFormText name="name" label="名" />
                <ProFormText name="surname" label="姓" />
                <ProFormText
                  name="phoneNumber"
                  label="手机号"
                  disabled={contactDisabled}
                />
                {showLockout && (
                  <ProFormSwitch
                    name="lockoutEnabled"
                    label="允许登录失败锁定"
                    extra="连续登录失败达到系统阈值时暂时锁定账号。"
                  />
                )}
              </>
            ),
          },
        ]}
      />
    </ModalForm>
  );
};
