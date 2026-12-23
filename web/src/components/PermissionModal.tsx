import { useAccess, useModel } from '@umijs/max';
import { Alert, App, Empty, Modal, Spin, Tabs } from 'antd';
import type { DataNode } from 'antd/es/tree';
import type React from 'react';
import { useEffect, useMemo, useRef, useState } from 'react';
import {
  getPermissions,
  type PermissionGrantInfo,
  type PermissionGroup,
  type PermissionProvider,
  type PermissionRequestContext,
  updatePermissions,
} from '@/abp/permissions';
import { getTenantId } from '@/abp/tenant';
import TreePanel from '@/components/TreePanel';

type PermissionModalProps = {
  open: boolean;
  title: string;
  providerName: PermissionProvider;
  providerKey?: string;
  onClose: () => void;
};

// 外部约束：ABP 的 isGranted 包含继承权限。修改风险：直接回填会把角色授权误作个人直授。
function directGrant(
  item: PermissionGrantInfo,
  providerName: PermissionProvider,
  providerKey: string,
) {
  const providers = item.grantedProviders;
  if (!providers) return item.isGranted;
  return providers.some(
    (provider) =>
      provider.providerName === providerName &&
      provider.providerKey === providerKey,
  );
}

function editableGroups(
  groups: PermissionGroup[],
  providerName: PermissionProvider,
  providerKey: string,
) {
  return groups
    .filter((group) => group.permissions?.length)
    .map((group) => ({
      ...group,
      permissions: group.permissions.map((item) => {
        const direct = directGrant(item, providerName, providerKey);
        const inherited = item.grantedProviders?.some(
          (p) => p.providerName === 'R',
        );
        return {
          ...item,
          isGranted: direct,
          isEditable: item.isEditable !== false,
          displayName: inherited
            ? `${item.displayName}（${direct ? '另有角色授权' : '由角色授予'}）`
            : item.displayName,
        };
      }),
    }));
}

function buildPermissionTree(permissions: PermissionGrantInfo[]): DataNode[] {
  const nodes = new Map<string, DataNode>();
  for (const item of permissions) {
    nodes.set(item.name, {
      key: item.name,
      title: item.displayName,
      children: [],
      disableCheckbox: item.isEditable === false,
    });
  }

  const roots: DataNode[] = [];
  for (const item of permissions) {
    const node = nodes.get(item.name);
    if (!node) continue;
    const parent = item.parentName ? nodes.get(item.parentName) : undefined;
    if (parent) {
      parent.children = parent.children || [];
      parent.children.push(node);
    } else {
      roots.push(node);
    }
  }
  return roots;
}

const PermissionModal: React.FC<PermissionModalProps> = (props) =>
  props.open && props.providerKey ? (
    <SessionPermissionModal
      key={JSON.stringify([props.providerName, props.providerKey])}
      {...props}
    />
  ) : null;

const SessionPermissionModal: React.FC<PermissionModalProps> = (props) => {
  const { initialState } = useModel('@@initialState');
  const access = useAccess();
  const actor = initialState?.currentUser?.userid;
  const tenant = initialState?.currentTenant?.id;
  const generation = initialState?.sessionGeneration;
  const [context] = useState(() => ({
    userId: actor ?? '',
    tenantId: getTenantId(),
    tenant,
    generation,
  }));
  const allowed =
    props.providerName === 'U'
      ? access.canManageUserPermissions
      : access.canManageOpenIddictApplicationPermissions;
  const valid =
    !!actor &&
    allowed &&
    !initialState?.tenantMissing &&
    actor === context.userId &&
    generation === context.generation &&
    tenant === context.tenant &&
    (!context.tenantId || context.tenantId === tenant) &&
    getTenantId() === context.tenantId;
  const { onClose } = props;
  useEffect(() => {
    if (!valid) onClose();
  }, [valid, onClose]);
  return valid ? <PermissionForm {...props} context={context} /> : null;
};

const PermissionForm: React.FC<
  PermissionModalProps & { context: PermissionRequestContext }
> = ({ context, open, title, providerName, providerKey, onClose }) => {
  const { message } = App.useApp();
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [readFailed, setReadFailed] = useState(false);
  const [verificationWarning, setVerificationWarning] = useState('');
  const [loadedTarget, setLoadedTarget] = useState<{
    providerName: string;
    providerKey: string;
  }>();
  const targetVersion = useRef(0);
  const [groups, setGroups] = useState<PermissionGroup[]>([]);
  const [checkedKeys, setCheckedKeys] = useState<string[]>([]);

  useEffect(() => {
    const version = ++targetVersion.current;
    let cancelled = false;
    setGroups([]);
    setCheckedKeys([]);
    setLoadedTarget(undefined);
    setReadFailed(false);
    setVerificationWarning('');
    setSaving(false);
    setLoading(false);
    if (!open || !providerKey) {
      return;
    }
    setLoading(true);
    getPermissions(providerName, providerKey, context)
      .then((result) => {
        if (cancelled) return;
        const nextGroups = editableGroups(
          result.groups,
          providerName,
          providerKey,
        );
        setGroups(nextGroups);
        const granted = nextGroups.flatMap((group) =>
          (group.permissions || [])
            .filter((item) => item.isGranted)
            .map((item) => item.name),
        );
        setCheckedKeys(granted);
        setLoadedTarget({ providerName, providerKey });
      })
      .catch(() => {
        if (!cancelled) setReadFailed(true);
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
      if (targetVersion.current === version) ++targetVersion.current;
    };
  }, [open, providerName, providerKey, message, context]);

  const permissions = useMemo(
    () => groups.flatMap((group) => group.permissions),
    [groups],
  );
  const groupsWithTrees = useMemo(
    () =>
      groups.map((group) => ({
        group,
        treeData: buildPermissionTree(group.permissions),
      })),
    [groups],
  );
  const grantedNames = useMemo(() => new Set(checkedKeys), [checkedKeys]);
  const changes = permissions
    .filter(
      (item) =>
        item.isEditable !== false &&
        item.isGranted !== grantedNames.has(item.name),
    )
    .map(({ name }) => ({ name, isGranted: grantedNames.has(name) }));
  const loaded =
    loadedTarget?.providerName === providerName &&
    loadedTarget?.providerKey === providerKey;
  const canSave =
    open &&
    !!providerKey &&
    loaded &&
    !loading &&
    !saving &&
    !verificationWarning &&
    permissions.length > 0;

  const setGroupChecks = (group: PermissionGroup, keys: React.Key[]) => {
    if (!canSave) return;
    const editable = new Set(
      group.permissions
        .filter((permission) => permission.isEditable !== false)
        .map((permission) => permission.name),
    );
    setCheckedKeys((previous) => [
      ...previous.filter((name) => !editable.has(name)),
      ...keys.map(String).filter((name) => editable.has(name)),
    ]);
  };

  const save = async () => {
    if (!canSave || !providerKey || !changes.length) {
      return;
    }
    const version = targetVersion.current;
    setSaving(true);
    let submitted = false;
    try {
      if (getTenantId() !== context.tenantId) {
        setVerificationWarning('租户已切换，请关闭后重新选择授权对象。');
        return;
      }
      await updatePermissions(providerName, providerKey, changes, context);
      if (targetVersion.current !== version) return;
      submitted = true;
      const current = await getPermissions(providerName, providerKey, context);
      if (targetVersion.current !== version) return;
      const verified = new Map(
        current.groups.flatMap((group) =>
          group.permissions.map(
            (item) =>
              [
                item.name,
                directGrant(item, providerName, providerKey),
              ] as const,
          ),
        ),
      );
      const missing = changes.filter(
        (change) => verified.get(change.name) !== change.isGranted,
      );
      if (missing.length) {
        const labels = missing.map(
          (change) =>
            permissions.find((item) => item.name === change.name)
              ?.displayName ?? change.name,
        );
        setVerificationWarning(
          `已提交，${missing.length} 项未生效或已不可见（${labels.join('、')}）。请关闭后重新核对。`,
        );
        return;
      }
      message.success('权限已保存并核对');
      onClose();
    } catch {
      if (targetVersion.current === version)
        setVerificationWarning(
          submitted
            ? '权限已提交，但回读失败。请关闭后重新核对。'
            : '未能确认保存结果，请关闭后重新核对。',
        );
    } finally {
      if (targetVersion.current === version) setSaving(false);
    }
  };

  return (
    <Modal
      title={title}
      open={open}
      onCancel={onClose}
      onOk={save}
      confirmLoading={saving}
      okButtonProps={{ disabled: !canSave || !changes.length }}
      closable={!saving}
      keyboard={!saving}
      cancelButtonProps={{ disabled: saving }}
      mask={{ closable: !saving }}
      width={840}
      destroyOnHidden
    >
      <Spin spinning={loading}>
        <div style={{ minHeight: 420 }}>
          {readFailed && (
            <Alert type="error" title="加载权限失败，请关闭后重试" showIcon />
          )}
          {loaded && verificationWarning && (
            <Alert type="warning" showIcon title={verificationWarning} />
          )}
          {loaded &&
            (groups.length ? (
              <>
                <p>
                  {providerName === 'U'
                    ? '勾选仅代表个人授权。角色和部门授权需在对应来源撤销。员工目录中的个人授权仅适用于本人，管理其他员工请通过角色设置范围。'
                    : '这里仅调整当前客户端的授权。'}
                  本次改动 {changes.length} 项
                </p>
                <Tabs
                  tabPlacement="start"
                  destroyOnHidden
                  style={{ height: 420 }}
                  items={groupsWithTrees.map(({ group, treeData }) => ({
                    key: group.name,
                    label: group.displayName,
                    children: (
                      <TreePanel
                        checkable
                        checkStrictly
                        disabled={!canSave}
                        expandAllOnDataReady
                        height={360}
                        checkedKeys={group.permissions
                          .filter((permission) =>
                            grantedNames.has(permission.name),
                          )
                          .map((permission) => permission.name)}
                        treeData={treeData}
                        toolbarExtra="父项和子项分别勾选"
                        onCheck={(keys) => setGroupChecks(group, keys)}
                      />
                    ),
                  }))}
                />
              </>
            ) : (
              <Empty
                image={Empty.PRESENTED_IMAGE_SIMPLE}
                description="没有可配置的权限"
              />
            ))}
        </div>
      </Spin>
    </Modal>
  );
};

export default PermissionModal;
