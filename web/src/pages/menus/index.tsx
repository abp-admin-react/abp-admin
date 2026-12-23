import { PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import { PageContainer } from '@ant-design/pro-components';
import { history, useAccess, useModel } from '@umijs/max';
import { App, Button, Flex, Grid, Input, Select, Table } from 'antd';
import type React from 'react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  deleteMenu,
  getMenuTree,
  getPermissionOptions,
  MENU_TYPE,
  type MenuSession,
  type MenuTreeDto,
  type PermissionOptionDto,
  updateMenu,
} from '@/abp/menus';
import type { AppInitialState } from '@/app';
import { isNotFound } from '@/requestErrorConfig';
import MenuButtonsModal, {
  canConfigureButtons,
} from './components/MenuButtonsModal';
import MenuFormModal from './components/MenuFormModal';
import { buildMenuColumns } from './components/menuColumns';
import {
  type MenuFilters,
  type MenuRow,
  menuRowKey,
  permissionLabels,
  queryMenuTree,
} from './components/menuTree';
import {
  buildPermissionTreeData,
  type MenuEditTarget,
  type TreeSelectNode,
  toMenuTreeSelectData,
} from './components/menuTypes';

const menuSession = (state: AppInitialState | undefined) =>
  JSON.stringify([
    state?.currentUser?.userid,
    state?.currentTenant?.id,
    state?.sessionGeneration,
    state?.rolePermissionRevision,
  ]);

function MenuManagement() {
  const { initialState, setInitialState } = useModel('@@initialState');
  const access = useAccess();
  const session = menuSession(initialState);
  const refreshSidebar = useCallback(() => {
    void setInitialState((state) =>
      state && !state.tenantMissing && menuSession(state) === session
        ? { ...state, menuRevision: (state.menuRevision ?? 0) + 1 }
        : state,
    );
  }, [session, setInitialState]);
  if (
    !access.canManageMenus ||
    !initialState?.currentUser?.userid ||
    initialState.tenantMissing
  )
    return null;
  return (
    <MenuWorkspace
      key={session}
      actor={initialState.currentUser.userid}
      tenant={initialState.currentTenant?.id ?? null}
      refreshSidebar={refreshSidebar}
    />
  );
}

function MenuWorkspace({
  actor,
  tenant,
  refreshSidebar,
}: {
  actor: string;
  tenant: string | null;
  refreshSidebar: () => void;
}) {
  const context = useMemo<MenuSession>(
    () => ({ expectedUserId: actor, expectedTenantId: tenant }),
    [actor, tenant],
  );
  const { message } = App.useApp();
  const access = useAccess();
  const canAuthorize = access.canManageRoles && access.canManageRolePermissions;
  const [buttons, setButtons] = useState<{ menu?: MenuTreeDto }>();
  const [toggling, setToggling] = useState<string>();
  const screens = Grid.useBreakpoint();
  const combined = !!screens.md && !screens.xxl;
  const compact = !!(screens.xs || (screens.sm && !screens.md));

  const [tree, setTree] = useState<MenuTreeDto[]>([]);
  const [loading, setLoading] = useState(false);
  const treeRequest = useRef<AbortController | null>(null);
  const [draft, setDraft] = useState('');
  const [keyword, setKeyword] = useState('');
  const [filters, setFilters] = useState<MenuFilters>({});
  const [expandedKeys, setExpandedKeys] = useState<React.Key[]>();
  const [filteredKeys, setFilteredKeys] = useState<React.Key[]>();
  const [editTarget, setEditTarget] = useState<MenuEditTarget>();
  const canEditTarget =
    editTarget?.mode === 'edit' ? access.canUpdateMenus : access.canCreateMenus;
  useEffect(() => {
    if (!canEditTarget) setEditTarget(undefined);
    if (!access.canUpdateMenus) setButtons(undefined);
  }, [canEditTarget, access.canUpdateMenus]);
  const [permissions, setPermissions] = useState<PermissionOptionDto[]>([]);
  const labels = useMemo(() => permissionLabels(permissions), [permissions]);
  const { rows, branchKeys, disabledBranches } = useMemo(
    () => queryMenuTree(tree, keyword, filters, labels),
    [tree, keyword, filters, labels],
  );
  const filtering = Boolean(
    keyword || Object.values(filters).some((values) => values?.length),
  );
  const expanded = filtering
    ? (filteredKeys ?? branchKeys)
    : (expandedKeys ?? []);
  const setExpanded = filtering ? setFilteredKeys : setExpandedKeys;
  const allExpanded =
    branchKeys.length > 0 && branchKeys.every((key) => expanded.includes(key));

  function search(value: string) {
    const next = value.trim();
    setDraft(next);
    if (next !== keyword) {
      setKeyword(next);
      setFilteredKeys(undefined);
    }
  }

  const reload = useCallback(async () => {
    treeRequest.current?.abort();
    const controller = new AbortController();
    treeRequest.current = controller;
    setLoading(true);
    try {
      const res = await getMenuTree(controller.signal, context);
      if (!controller.signal.aborted) setTree(res.items);
    } catch (error) {
      if (!controller.signal.aborted && isNotFound(error)) {
        message.error('无法读取菜单，请刷新重试');
      }
    } finally {
      if (!controller.signal.aborted) setLoading(false);
    }
  }, [message, context]);

  useEffect(() => {
    reload();
    return () => treeRequest.current?.abort();
  }, [reload]);

  const changed = useCallback(
    (action: '创建' | '更新' | '删除') => {
      if (treeRequest.current?.signal.aborted) return;
      message.success(`菜单已${action}`);
      refreshSidebar();
      reload();
    },
    [message, refreshSidebar, reload],
  );

  useEffect(() => {
    if (!access.canManageMenus) return;
    let active = true;
    getPermissionOptions(context)
      .then((res) => {
        if (active) setPermissions(res.items);
      })
      .catch((error) => {
        if (active && isNotFound(error))
          message.warning('暂无权限选项，按权限代码显示');
      });
    return () => {
      active = false;
    };
  }, [access.canManageMenus, message, context]);

  const menuTreeData = useMemo<TreeSelectNode[]>(
    () =>
      toMenuTreeSelectData(
        tree,
        editTarget?.mode === 'edit' ? editTarget.node.id : undefined,
      ),
    [tree, editTarget],
  );

  const permissionTreeData = useMemo<TreeSelectNode[]>(
    () => buildPermissionTreeData(permissions),
    [permissions],
  );

  const hasButtons = useMemo(() => {
    const hasPage = (node: MenuTreeDto): boolean =>
      canConfigureButtons(node) || node.children.some(hasPage);
    return access.canUpdateMenus && tree.some(hasPage);
  }, [tree, access.canUpdateMenus]);

  const toggleMenu = useCallback(
    async (node: MenuTreeDto) => {
      if (!node.concurrencyStamp || !access.canUpdateMenus) return;
      const {
        id,
        title,
        parentId,
        type,
        name,
        path,
        icon,
        orderNo,
        permissionName,
        isHide,
        isEnabled,
        remark,
        concurrencyStamp,
      } = node;
      setToggling(id);
      try {
        await updateMenu(
          id,
          {
            title,
            parentId,
            type,
            name,
            path,
            icon,
            orderNo,
            permissionName,
            isHide,
            isEnabled: !isEnabled,
            remark,
            concurrencyStamp,
          },
          context,
        );
        changed('更新');
      } catch (error) {
        if (isNotFound(error)) message.warning('菜单已删除，正在刷新列表');
        reload();
      } finally {
        setToggling(undefined);
      }
    },
    [access.canUpdateMenus, changed, reload, message, context],
  );

  const columns = useMemo(
    () =>
      buildMenuColumns(
        {
          canCreateMenus: !!access.canCreateMenus,
          canUpdateMenus: !!access.canUpdateMenus,
          canDeleteMenus: !!access.canDeleteMenus,
          onAuthorize: canAuthorize
            ? (menu, feature) => {
                history.push(
                  `/administration/identity/roles?menuId=${encodeURIComponent(menu.id)}`,
                  {
                    menuTitle: menu.title,
                    menuPath: menu.path,
                    ...(feature
                      ? {
                          permissionName: feature.name,
                          permissionTitle: feature.label,
                        }
                      : {}),
                  },
                );
              }
            : undefined,
          onButtons: (menu) => setButtons({ menu }),
          onToggle: toggleMenu,
          toggling,
          onEdit: (node) => setEditTarget({ mode: 'edit', node }),
          onCopy: (copyOf) => setEditTarget({ mode: 'create', copyOf }),
          onAddChild: (node) => setEditTarget({ mode: 'create', parent: node }),
          onDelete: async (node) => {
            try {
              await deleteMenu(node.id, context);
              changed('删除');
            } catch (error) {
              if (treeRequest.current?.signal.aborted) return;
              if (!isNotFound(error)) throw error;
              message.warning('菜单不存在或已删除，正在刷新列表');
              reload();
            }
          },
        },
        filters,
        { compact, combined, labels },
      ),
    [
      access.canCreateMenus,
      access.canUpdateMenus,
      access.canDeleteMenus,
      canAuthorize,
      context,
      changed,
      message,
      reload,
      filters,
      toggleMenu,
      toggling,
      compact,
      combined,
      labels,
    ],
  );

  return (
    <PageContainer>
      <Flex gap={8} align="center" wrap style={{ marginBottom: 12 }}>
        <Input.Search
          aria-label="搜索菜单"
          placeholder="菜单、路由或权限标识"
          style={{ width: compact ? '100%' : 285 }}
          maxLength={512}
          allowClear
          value={draft}
          onChange={(event) => setDraft(event.target.value)}
          onSearch={(value, event) => {
            const key = event?.nativeEvent;
            if (
              key instanceof KeyboardEvent &&
              (key.isComposing || key.keyCode === 229)
            )
              return;
            search(value);
          }}
        />
        <Select
          aria-label="筛选类型"
          style={{ width: 112 }}
          placeholder="全部类型"
          allowClear
          value={filters.type?.[0]}
          options={[
            { label: '目录', value: MENU_TYPE.Catalog },
            { label: '菜单', value: MENU_TYPE.Menu },
            { label: '按钮', value: 'button' },
          ]}
          onChange={(type) => {
            setFilters({ ...filters, type: type ? [type] : null });
            setFilteredKeys(undefined);
          }}
        />
        <Button
          disabled={branchKeys.length === 0}
          onClick={() => setExpanded(allExpanded ? [] : branchKeys)}
        >
          {allExpanded ? '折叠全部' : '展开全部'}
        </Button>
        <Button
          icon={<ReloadOutlined aria-hidden />}
          aria-label="刷新菜单树"
          title="刷新菜单树"
          loading={loading}
          onClick={reload}
        />
        {filtering && (
          <Button
            onClick={() => {
              search('');
              setFilters({});
              setFilteredKeys(undefined);
            }}
          >
            清除筛选
          </Button>
        )}
        {access.canCreateMenus && (
          <Button
            type="primary"
            icon={<PlusOutlined aria-hidden />}
            style={{ marginInlineStart: 'auto' }}
            onClick={() => setEditTarget({ mode: 'create' })}
          >
            新增
          </Button>
        )}
      </Flex>
      <Table<MenuRow>
        aria-label="菜单树"
        rowKey={menuRowKey}
        columns={columns}
        dataSource={rows}
        loading={loading}
        size="small"
        pagination={false}
        scroll={compact ? undefined : { x: 882 }}
        expandable={{
          indentSize: compact ? 12 : 14,
          expandedRowKeys: expanded,
          onExpandedRowsChange: (keys) => setExpanded([...keys]),
        }}
        onChange={(_page, nextFilters, _sorter, extra) => {
          if (extra.action === 'filter') {
            setFilters({ ...nextFilters, type: filters.type ?? null });
            setFilteredKeys(undefined);
          }
        }}
      />
      <MenuFormModal
        context={context}
        target={canEditTarget ? editTarget : undefined}
        onChooseButton={
          hasButtons
            ? () => {
                setEditTarget(undefined);
                setButtons({});
              }
            : undefined
        }
        menuTreeData={menuTreeData}
        permissionTreeData={permissionTreeData}
        labels={labels}
        disabledBranches={disabledBranches}
        onClose={() => setEditTarget(undefined)}
        onSaved={changed}
      />
      {buttons && hasButtons && (
        <MenuButtonsModal
          context={context}
          tree={tree}
          initial={buttons.menu}
          labels={labels}
          onClose={() => setButtons(undefined)}
          onRefresh={reload}
          onSaved={(path) => {
            setButtons(undefined);
            setExpanded([...new Set([...expanded, ...path])]);
            message.success('按钮已更新');
            reload();
          }}
        />
      )}
    </PageContainer>
  );
}

export default MenuManagement;
