import { history, useIntl } from '@umijs/max';
import { Alert, App, Button, Empty, Modal, Space, Spin, Tag } from 'antd';
import { createStyles } from 'antd-style';
import type React from 'react';
import {
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import type { IdentityRoleDto } from '@/abp/identity';
import {
  getRolePermissions,
  type PermissionGrantInfo,
  type PermissionGroup,
  type PermissionRequestContext,
  type RolePermissionListResult,
  type RolePermissionMenu,
  updateRolePermissions,
} from '@/abp/permissions';
import { getTenantId } from '@/abp/tenant';
import {
  isNotFound,
  RequestSessionContextChangedError,
} from '@/requestErrorConfig';
import RolePermissionEditorBody from './RolePermissionEditorBody';
import { affectedMenus } from './rolePermissionIndex';
import { buildPermissionNavigation } from './rolePermissionNavigation';
import { adminRoleLabel, isBuiltInAdmin } from './rolePresentation';

type Props = {
  role: IdentityRoleDto;
  userId: string;
  tenantId?: string;
  tenantName?: string;
  initialMenuId?: string;
  initialMenuPath?: string;
  initialPermissionName?: string;
  chainEnabled?: boolean;
  permissionGuidance?: {
    Notice: React.ComponentType<{
      permissions: ReadonlyMap<string, PermissionGrantInfo>;
      changes: ReadonlyMap<string, boolean>;
      disabled: boolean;
      onChange: (updates: GrantChange[]) => void;
    }>;
    description: (name: string) => string | undefined;
  };
  onClose: () => void;
  onRefreshSession: () => void;
  onStaleRole?: () => void;
};

type Phase =
  | 'loading'
  | 'loadFailed'
  | 'ready'
  | 'saving'
  | 'submitted'
  | 'conflict'
  | 'unknown'
  | 'stale';
type GrantChange = { name: string; isGranted: boolean };

const useStyles = createStyles(({ css }) => ({
  container: css`
    display: flex;
    flex-direction: column;
    block-size: 85dvh;
    max-block-size: 85dvh;
    overflow: clip;
  `,
  body: css`
    display: flex;
    flex-direction: column;
    flex: 1 1 auto;
    min-block-size: 0;
    overflow: clip;
  `,
  footer: css`
    display: flex;
    align-items: center;
    gap: 4px 12px;
    flex-wrap: wrap;
    justify-content: flex-end;
    & > [role=status] {
      margin-inline-end: auto;
      font-size: 13px;
    }
  `,
  shell: css`
    display: flex;
    flex-direction: column;
    flex: 1 1 auto;
    gap: 12px;
    min-block-size: 0;
    overflow: clip;
    block-size: 100%;
  `,
}));

function indexPermissions(groups: PermissionGroup[]) {
  return new Map(
    groups.flatMap((group) =>
      group.permissions.map((item) => [item.name, item] as const),
    ),
  );
}

function rebase(
  groups: PermissionGroup[],
  desired: ReadonlyMap<string, boolean>,
) {
  const permissions = indexPermissions(groups);
  const pending = new Map<string, boolean>();
  const expected: GrantChange[] = [];
  const unavailable: string[] = [];
  for (const [name, grant] of desired) {
    const item = permissions.get(name);
    if (item?.isGranted === grant) continue;
    if (!item || item.isEditable === false) {
      unavailable.push(
        `${grant ? '授予' : '撤销'} ${item?.displayName ?? name}（${name}）`,
      );
    } else {
      pending.set(name, grant);
      expected.push({ name, isGranted: item.isGranted });
    }
  }
  return { pending, unavailable, expected };
}

function responseOf(error: unknown) {
  return (
    error as {
      response?: { status?: number; data?: { error?: { code?: string } } };
    } | null
  )?.response;
}

const RolePermissionEditor: React.FC<Props> = ({
  role,
  userId,
  tenantId,
  tenantName,
  initialMenuId,
  initialMenuPath,
  initialPermissionName,
  chainEnabled,
  permissionGuidance,
  onClose,
  onRefreshSession,
  onStaleRole,
}) => {
  const { styles } = useStyles();
  const intl = useIntl();
  const { modal, message } = App.useApp();
  const [permissionList, setPermissionList] =
    useState<RolePermissionListResult>();
  const [changes, setChanges] = useState(new Map<string, boolean>());
  const [phase, setPhase] = useState<Phase>('loading');
  const [notice, setNotice] = useState('');
  const [loadAttempt, setLoadAttempt] = useState(0);
  const alive = useRef(false);
  const [requestContext] = useState<PermissionRequestContext>(() => ({
    userId,
    tenantId: getTenantId(),
  }));
  const permissions = useMemo(
    () => indexPermissions(permissionList?.groups ?? []),
    [permissionList],
  );
  const usages = useMemo(
    () =>
      permissionList?.permissionUsages &&
      new Map(
        permissionList.permissionUsages.map((usage) => [usage.name, usage]),
      ),
    [permissionList],
  );
  const navigation = useMemo(
    () =>
      buildPermissionNavigation(
        permissionList?.groups ?? [],
        permissionList?.menuTree,
        (id, defaultMessage) => intl.formatMessage({ id, defaultMessage }),
        chainEnabled,
        usages,
      ),
    [permissionList, intl, chainEnabled, usages],
  );
  const busy = phase === 'saving';
  const awaitingVerification =
    phase === 'submitted' || phase === 'unknown' || phase === 'conflict';

  useLayoutEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
    };
  }, []);

  function sameTenant() {
    const id = getTenantId();
    return id === requestContext.tenantId && (!id || id === tenantId);
  }

  useEffect(() => {
    let cancelled = false;
    setPhase('loading');
    readCurrentGroups()
      .then((result) => {
        if (cancelled || !result) return;
        if (
          initialMenuId &&
          (initialPermissionName || (initialMenuPath && result.menuTree))
        ) {
          const matches = (item: RolePermissionMenu): boolean =>
            item.id === initialMenuId
              ? (!initialMenuPath || item.path === initialMenuPath) &&
                (!initialPermissionName ||
                  item.permissionNames.includes(initialPermissionName))
              : item.children.some(matches);
          if (
            !result.menuTree?.some(matches) ||
            (initialPermissionName &&
              !indexPermissions(result.groups).has(initialPermissionName))
          ) {
            setPhase('stale');
            setNotice(
              initialPermissionName
                ? '所选按钮已变更或不可用，请关闭后从菜单管理重新选择。'
                : '菜单指向已变化，请关闭后从菜单管理重新选择。',
            );
            return;
          }
        }
        setPermissionList(result);
        setPhase('ready');
      })
      .catch((error) => {
        if (!cancelled && !handleTargetError(error)) setPhase('loadFailed');
      });
    return () => {
      cancelled = true;
    };
  }, [
    role.id,
    role.name,
    loadAttempt,
    tenantId,
    requestContext,
    initialMenuId,
    initialMenuPath,
    initialPermissionName,
  ]);

  const hasChanges = changes.size > 0;
  const readOnly = isBuiltInAdmin(role.name);
  const notGranted = readOnly
    ? Array.from(permissions.values()).filter(
        (permission) => !permission.isGranted,
      )
    : [];
  const adding = [...changes.values()].filter(Boolean).length;
  const removing = changes.size - adding;
  const summary = [
    adding && `新增 ${adding} 项`,
    removing && `撤销 ${removing} 项`,
  ]
    .filter(Boolean)
    .join('，');

  useEffect(() => {
    if (!hasChanges) return;
    let confirmation: ReturnType<typeof modal.confirm> | undefined;
    const unblock = history?.block?.((transition) => {
      if (transition.location.pathname === '/user/login') {
        unblock?.();
        onClose();
        transition.retry();
        return;
      }
      if (busy || confirmation) return;
      confirmation = modal.confirm({
        title: awaitingVerification
          ? '结束本次核对并离开？'
          : '放弃当前角色未保存的权限变更并离开？',
        okText: awaitingVerification ? '结束核对' : '放弃变更',
        cancelText: awaitingVerification ? '继续核对' : '继续编辑',
        focusable: { autoFocusButton: 'cancel' },
        afterClose: () => {
          confirmation = undefined;
        },
        onOk: () => {
          unblock?.();
          onClose();
          transition.retry();
        },
      });
    });
    return () => {
      unblock?.();
      confirmation?.destroy();
    };
  }, [hasChanges, busy, awaitingVerification, onClose, modal]);

  function edit(updates: GrantChange[]) {
    if (readOnly || phase !== 'ready') return;
    setChanges((previous) => {
      const next = new Map(previous);
      for (const { name, isGranted } of updates) {
        const original = permissions.get(name);
        if (!original || original.isEditable === false) continue;
        if (original.isGranted === isGranted) next.delete(name);
        else next.set(name, isGranted);
      }
      return next;
    });
  }

  function stale(text: string) {
    setPhase('stale');
    setNotice(text);
    onStaleRole?.();
  }

  function checkContext() {
    if (!alive.current) return false;
    if (sameTenant()) return true;
    stale('租户已切换，请关闭并重新打开角色。');
    return false;
  }

  function handleTargetError(error: unknown, prefix = '') {
    if (!checkContext()) return true;
    const response = responseOf(error);
    const code = response?.data?.error?.code;
    let reason: string;
    if (error instanceof RequestSessionContextChangedError) {
      reason = error.message;
    } else if (isNotFound(error)) {
      reason = '角色已删除或不可见，请关闭并重新选择角色。';
    } else if (
      response?.status === 409 &&
      code === 'AbpAdmin:RolePermissionTargetChanged'
    ) {
      reason = '角色名称已变更，请关闭并重新选择角色。';
    } else if (
      response?.status === 409 &&
      code === 'AbpAdmin:RolePermissionNameAmbiguous'
    ) {
      reason =
        '当前租户存在同名角色，无法确认权限归属。请联系管理员核查角色记录。';
    } else {
      return false;
    }
    stale(`${prefix}${reason}`);
    return true;
  }

  async function readCurrentGroups() {
    if (!checkContext()) return;
    const result = await getRolePermissions(role, requestContext);
    if (!checkContext()) return;
    return result;
  }

  function finish() {
    setChanges(new Map());
    message.success('角色权限已核对');
    onClose();
  }

  function checkDraftTarget(
    fresh: RolePermissionListResult,
    pending: ReadonlyMap<string, boolean>,
    rechecking = false,
  ) {
    if (
      fresh.permissionUsages?.some(
        ({ name, individualOnly }) =>
          individualOnly &&
          pending.has(name) &&
          !usages?.get(name)?.individualOnly,
      )
    ) {
      stale('部分操作现需单独勾选，请关闭后重新确认授权。');
      return false;
    }
    if (
      fresh.isDefault !== undefined &&
      (permissionList?.isDefault ?? role.isDefault) !== fresh.isDefault
    ) {
      stale('旧版默认角色标记已变化，请关闭后重新选择角色。');
      return false;
    }
    if (
      affectedMenus(permissionList?.menuTree, pending) !==
      affectedMenus(fresh.menuTree, pending)
    ) {
      stale(
        rechecking
          ? '核对时发现菜单配置已变化，请关闭后重新选择角色。'
          : '保存失败，菜单配置已变化，请刷新页面后重试。',
      );
      return false;
    }
    return true;
  }

  async function verify(
    desired: ReadonlyMap<string, boolean>,
    acknowledged: boolean,
  ) {
    setPhase('saving');
    try {
      const fresh = await readCurrentGroups();
      if (!fresh) return;
      const { pending, unavailable } = rebase(fresh.groups, desired);
      if (!acknowledged) onRefreshSession();
      if (pending.size && !checkDraftTarget(fresh, pending, true)) return;
      setPermissionList(fresh);
      setChanges(pending);
      if (!pending.size && !unavailable.length) {
        finish();
        return;
      }
      setPhase('ready');
      const unavailableText = unavailable.length
        ? ` 当前不可编辑或已移除：${unavailable.join('、')}。`
        : '';
      setNotice(
        `核对发现 ${pending.size + unavailable.length} 项未生效。${pending.size ? '可编辑的改动已保留，请复核后再保存。' : ''}${unavailableText}`,
      );
    } catch (error) {
      if (
        handleTargetError(
          error,
          acknowledged ? '已提交，无法核对。' : '提交结果待核实。',
        )
      )
        return;
      setPhase(acknowledged ? 'submitted' : 'unknown');
      setNotice(
        acknowledged
          ? '已提交，无法核对角色权限。恢复读取后可重新核对。'
          : '提交结果待核实。请先重新核对，再决定是否保存。',
      );
    }
  }

  async function save() {
    if (readOnly || phase !== 'ready' || !changes.size) return;
    setPhase('saving');
    setNotice('');
    let desired: Map<string, boolean>;
    let expected: GrantChange[];
    let expectedIsDefault: boolean | undefined;
    try {
      const fresh = await readCurrentGroups();
      if (!fresh) return;
      const {
        pending,
        unavailable,
        expected: before,
      } = rebase(fresh.groups, changes);
      expectedIsDefault = fresh.isDefault;
      if (!checkDraftTarget(fresh, pending)) return;
      desired = pending;
      expected = before;
      setPermissionList(fresh);
      setChanges(pending);
      if (unavailable.length) {
        setPhase('ready');
        setNotice(
          `权限范围已变化，本次尚未提交。以下改动已无法操作：${unavailable.join('、')}。请复核剩余改动。`,
        );
        return;
      }
      if (!desired.size) {
        onRefreshSession();
        finish();
        return;
      }
    } catch (error) {
      if (!handleTargetError(error)) {
        setPhase('ready');
        setNotice('未能读取角色的最新权限，本次尚未提交。');
      }
      return;
    }
    try {
      await updateRolePermissions(
        role,
        Array.from(desired, ([name, isGranted]) => ({ name, isGranted })),
        requestContext,
        expected,
        expectedIsDefault,
      );
    } catch (error) {
      if (handleTargetError(error)) return;
      const status = responseOf(error)?.status;
      if (status === 409) {
        setPhase('conflict');
        setNotice('授权状态已变化，本次未保存。草稿已保留，请重新核对。');
      } else if (status && status >= 400 && status < 500 && status !== 408) {
        setPhase('ready');
        setNotice('服务端拒绝了本次提交，草稿已保留。请核对角色与权限后重试。');
      } else {
        setPhase('unknown');
        setNotice('提交结果待核实。请先重新核对，再决定是否保存。');
        onRefreshSession();
      }
      return;
    }
    if (!checkContext()) return;
    onRefreshSession();
    await verify(desired, true);
  }

  function close() {
    if (busy) return;
    if (!changes.size || phase === 'stale') {
      onClose();
      return;
    }
    modal.confirm({
      title: awaitingVerification ? '结束本次核对？' : '放弃未保存的变更？',
      okText: awaitingVerification ? '结束核对' : '放弃变更',
      cancelText: awaitingVerification ? '继续核对' : '继续编辑',
      focusable: { autoFocusButton: 'cancel' },
      onOk: onClose,
    });
  }

  return (
    <Modal
      open
      centered
      width="min(940px, 100%)"
      style={{ maxWidth: '100%', marginInline: 'auto' }}
      classNames={{ container: styles.container, body: styles.body }}
      title={
        <Space wrap>
          <span>
            菜单权限 ·{' '}
            <span>{readOnly ? adminRoleLabel(tenantId) : role.name}</span>
          </span>
          {readOnly && <Tag color="blue">只读</Tag>}
          <Tag>{tenantName || tenantId || '平台'}</Tag>
          {(permissionList?.isDefault ?? role.isDefault) && (
            <Tag color="warning">旧版默认角色</Tag>
          )}
        </Space>
      }
      onCancel={close}
      closable={!busy}
      mask={{ closable: !busy }}
      keyboard={!busy}
      footer={
        <div className={styles.footer}>
          {hasChanges && (
            <span role="status">
              {phase !== 'ready' && '本次改动 · '}
              {summary}
            </span>
          )}
          <Space>
            <Button onClick={close} disabled={busy}>
              关闭
            </Button>
            {!readOnly &&
              (awaitingVerification ? (
                <Button
                  type="primary"
                  onClick={() => void verify(changes, phase === 'submitted')}
                >
                  重新核对
                </Button>
              ) : (
                <Button
                  type="primary"
                  onClick={save}
                  loading={busy}
                  disabled={phase !== 'ready' || !changes.size}
                >
                  保存变更
                </Button>
              ))}
          </Space>
        </div>
      }
    >
      <div className={styles.shell}>
        {readOnly && (
          <Alert
            type="info"
            showIcon
            title={
              <details>
                <summary style={{ cursor: 'pointer' }}>
                  内置管理员的权限由系统维护，仅供查看。自批等敏感操作需单独授权。
                </summary>
                初始化时自动补齐{tenantId ? '当前租户' : '宿主端'}
                的全部常规权限。业务审批规则仍然生效。
                {notGranted.length > 0 && (
                  <div style={{ maxHeight: 84, overflowY: 'auto' }}>
                    未授权（{notGranted.length}）{' '}
                    {notGranted
                      .map(({ displayName, name }) => displayName || name)
                      .join('、')}
                  </div>
                )}
              </details>
            }
          />
        )}
        {notice && (
          <Alert
            type={phase === 'stale' ? 'error' : 'warning'}
            showIcon
            title={notice}
          />
        )}
        {phase === 'loading' ? (
          <Spin description="加载角色权限">
            <div style={{ minBlockSize: 200 }} />
          </Spin>
        ) : phase === 'loadFailed' ? (
          <Alert
            type="error"
            title="加载角色权限失败"
            showIcon
            action={
              <Button onClick={() => setLoadAttempt((attempt) => attempt + 1)}>
                重新加载
              </Button>
            }
          />
        ) : permissions.size && permissionList ? (
          <RolePermissionEditorBody
            initialMenuId={initialMenuId}
            initialPermissionName={initialPermissionName}
            groups={permissionList.groups}
            navigation={navigation}
            usages={usages}
            fallbackDescription={permissionGuidance?.description}
            changes={changes}
            readOnly={readOnly}
            disabled={phase !== 'ready'}
            onChange={edit}
          >
            {!readOnly && permissionGuidance && (
              <permissionGuidance.Notice
                permissions={permissions}
                changes={changes}
                disabled={phase !== 'ready'}
                onChange={edit}
              />
            )}
          </RolePermissionEditorBody>
        ) : (
          phase !== 'stale' && <Empty description="没有可配置的权限" />
        )}
      </div>
    </Modal>
  );
};

export default RolePermissionEditor;
