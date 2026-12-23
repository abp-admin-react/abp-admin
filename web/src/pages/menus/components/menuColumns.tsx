import {
  AppstoreOutlined,
  CopyOutlined,
  DeleteOutlined,
  FolderOutlined,
  LinkOutlined,
  LockOutlined,
  SearchOutlined,
} from '@ant-design/icons';
import {
  Button,
  Input,
  Popconfirm,
  Popover,
  Space,
  Switch,
  type TableColumnsType,
  Tag,
} from 'antd';
import type { ColumnType } from 'antd/es/table';
import { toMenuIcon } from '@/abp/menuIcons';
import { MENU_TYPE, type MenuTreeDto } from '@/abp/menus';
import { canConfigureButtons } from './MenuButtonsModal';
import { MenuConditions } from './MenuConditions';
import { type MenuFilters, type MenuRow, menuPermissions } from './menuTree';

type MenuActions = {
  canCreateMenus: boolean;
  canUpdateMenus: boolean;
  canDeleteMenus: boolean;
  onAuthorize?: (node: MenuTreeDto, feature?: MenuRow['feature']) => void;
  onButtons?: (node: MenuTreeDto) => void;
  onToggle?: (node: MenuTreeDto) => void;
  toggling?: string;
  onCopy?: (node: MenuTreeDto) => void;
  onEdit: (node: MenuTreeDto) => void;
  onAddChild: (node: MenuTreeDto) => void;
  onDelete: (node: MenuTreeDto) => void | Promise<void>;
};

const collator = new Intl.Collator('zh-CN', {
  numeric: true,
  sensitivity: 'base',
});

function PermissionKey({
  row,
  labels,
  iconOnly = false,
}: {
  iconOnly?: boolean;
  row: MenuRow;
  labels?: ReadonlyMap<string, string>;
}) {
  const { menu, feature } = row;
  if (feature)
    return (
      <div
        style={{ display: 'flex', gap: 4, alignItems: 'center', minWidth: 0 }}
      >
        <span
          title={feature.name}
          style={{
            whiteSpace: 'nowrap',
            overflow: 'hidden',
            textOverflow: 'ellipsis',
          }}
        >
          {feature.name}
        </span>
        {feature.pages.length > 1 && (
          <Popover
            title="使用同一权限的菜单"
            trigger={['hover', 'click', 'focus']}
            content={
              <div>
                {feature.pages.map((page) => (
                  <div key={page.id}>{page.title}</div>
                ))}
              </div>
            }
          >
            <Button
              size="small"
              type="text"
              aria-label={`查看共用该权限的${feature.pages.length}个页面`}
              icon={<LinkOutlined />}
            />
          </Popover>
        )}
      </div>
    );
  const keys = menuPermissions(menu);
  if (!keys.length) return null;
  return (
    <Popover
      title="侧栏显示条件"
      trigger={['hover', 'focus', 'click']}
      content={
        <div style={{ maxWidth: 'min(320px,76vw)' }}>
          <MenuConditions
            required={menu.permissionName}
            any={menu.anyPermissionNames}
            labels={labels}
          />
        </div>
      }
    >
      <Button
        type="text"
        size="small"
        aria-label={`查看${menu.title}的显示条件`}
        style={{ maxWidth: '100%', paddingInline: 0, fontWeight: 'normal' }}
      >
        {iconOnly ? (
          <LockOutlined />
        ) : (
          <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>
            {keys.length === 1 ? keys[0] : `${keys.length} 个条件`}
          </span>
        )}
      </Button>
    </Popover>
  );
}

function searchColumn(
  label: string,
): Pick<ColumnType<MenuRow>, 'filterDropdown' | 'filterIcon'> {
  return {
    filterIcon: (active) => (
      <SearchOutlined
        aria-label={`筛选${label}`}
        style={{ color: active ? 'var(--ant-color-primary)' : undefined }}
      />
    ),
    filterDropdown: ({
      selectedKeys,
      setSelectedKeys,
      confirm,
      clearFilters,
    }) => (
      <Space orientation="vertical" style={{ padding: 8 }}>
        <Input
          aria-label={`查询${label}`}
          placeholder={`输入${label}`}
          value={String(selectedKeys[0] ?? '')}
          allowClear
          onChange={(event) =>
            setSelectedKeys(event.target.value ? [event.target.value] : [])
          }
          onPressEnter={() => confirm()}
        />
        <Space>
          <Button type="primary" size="small" onClick={() => confirm()}>
            筛选
          </Button>
          <Button
            size="small"
            onClick={() =>
              clearFilters?.({ confirm: true, closeDropdown: true })
            }
          >
            重置
          </Button>
        </Space>
      </Space>
    ),
  };
}

export function buildMenuColumns(
  actions: MenuActions,
  filters: MenuFilters,
  {
    compact = false,
    combined = false,
    labels,
  }: {
    compact?: boolean;
    combined?: boolean;
    labels?: ReadonlyMap<string, string>;
  } = {},
): TableColumnsType<MenuRow> {
  const type = ({ menu, feature }: MenuRow) =>
    feature ? (
      <Tag>按钮</Tag>
    ) : menu.type === MENU_TYPE.Catalog ? (
      <Tag color="orange">目录</Tag>
    ) : (
      <Tag color="blue">菜单</Tag>
    );
  const status = ({ menu, disabledAncestor, feature }: MenuRow) => {
    if (feature) return null;
    if (disabledAncestor)
      return <Tag title={`「${disabledAncestor}」已停用`}>上级停用</Tag>;
    if (menu.isHide)
      return <Tag color="warning">{menu.isEnabled ? '隐藏' : '停用'}</Tag>;
    if (!actions.canUpdateMenus || !actions.onToggle || !menu.concurrencyStamp)
      return menu.isEnabled ? <Tag color="success">启用</Tag> : <Tag>停用</Tag>;
    return (
      <Popconfirm
        title={`确认${menu.isEnabled ? '停用' : '启用'}「${menu.title}」？`}
        description={
          menu.children.length
            ? '同时影响下级菜单的显示，不改变角色授权。'
            : undefined
        }
        onConfirm={() => actions.onToggle?.(menu)}
      >
        <Switch
          size="small"
          aria-label={`${menu.title}启用状态`}
          checked={menu.isEnabled}
          loading={actions.toggling === menu.id}
          disabled={!!actions.toggling}
        />
      </Popconfirm>
    );
  };
  const actionStyle = compact ? { padding: 0, minHeight: 36 } : { padding: 0 };
  const controls = ({ menu, disabledAncestor, feature }: MenuRow) => {
    const authorize =
      actions.onAuthorize &&
      menu.isEnabled &&
      !menu.isHide &&
      !disabledAncestor &&
      menu.type === MENU_TYPE.Menu &&
      (menu.pagePermissionNames === undefined ||
        menu.pagePermissionNames.length > 0);
    return (
      <Space size={compact ? 12 : 8} wrap={compact}>
        {!feature && actions.canUpdateMenus && (
          <Button
            size="small"
            type="link"
            style={actionStyle}
            onClick={() => actions.onEdit(menu)}
          >
            编辑
          </Button>
        )}
        {!feature &&
          actions.canCreateMenus &&
          menu.type === MENU_TYPE.Catalog && (
            <Button
              size="small"
              type="link"
              style={actionStyle}
              onClick={() => actions.onAddChild(menu)}
            >
              新增子级
            </Button>
          )}
        {!feature &&
          actions.canUpdateMenus &&
          actions.onButtons &&
          canConfigureButtons(menu) && (
            <Button
              size="small"
              type="link"
              style={actionStyle}
              onClick={() => actions.onButtons?.(menu)}
            >
              配置按钮
            </Button>
          )}
        {authorize && (
          <Button
            size="small"
            type="link"
            style={actionStyle}
            aria-label={`为${feature?.label ?? menu.title}设置角色授权`}
            onClick={() => actions.onAuthorize?.(menu, feature)}
          >
            角色授权
          </Button>
        )}
        {!feature && actions.canCreateMenus && actions.onCopy && (
          <Button
            size="small"
            type="link"
            style={actionStyle}
            onClick={() => actions.onCopy?.(menu)}
            aria-label="复制"
            title="复制"
            icon={<CopyOutlined />}
          />
        )}
        {!feature && actions.canDeleteMenus && !menu.children.length && (
          <Popconfirm
            title={`确认删除「${menu.title}」？`}
            description="删除侧栏入口不会撤销角色权限。"
            onConfirm={() => actions.onDelete(menu)}
          >
            <Button
              size="small"
              type="link"
              style={actionStyle}
              danger
              aria-label="删除"
              title="删除"
              icon={<DeleteOutlined />}
            />
          </Popconfirm>
        )}
      </Space>
    );
  };
  return [
    {
      title: '菜单名称',
      key: 'title',
      width: compact ? undefined : 252,
      ...searchColumn('名称'),
      filteredValue: filters.title ?? null,
      sorter: (a, b) =>
        collator.compare(
          a.feature?.label ?? a.menu.title,
          b.feature?.label ?? b.menu.title,
        ),
      render: (_, row) => (
        <>
          <div
            style={{
              display: 'flex',
              alignItems: 'center',
              gap: 5,
              minWidth: 0,
              overflow: 'hidden',
            }}
          >
            {row.feature ? (
              <AppstoreOutlined />
            ) : (
              (toMenuIcon(row.menu.icon) ??
              (row.menu.type === MENU_TYPE.Catalog && <FolderOutlined />))
            )}
            <span
              title={row.feature?.label ?? row.menu.title}
              style={
                compact
                  ? { overflowWrap: 'anywhere' }
                  : {
                      whiteSpace: 'nowrap',
                      overflow: 'hidden',
                      textOverflow: 'ellipsis',
                    }
              }
            >
              {row.feature?.label ?? row.menu.title}
            </span>
            {compact && type(row)}
          </div>
          {compact && (
            <div style={{ clear: 'both', display: 'grid', gap: 4 }}>
              {!row.feature && row.menu.path && (
                <span style={{ overflowWrap: 'anywhere' }}>
                  {row.menu.path}
                </span>
              )}
              <div>
                <PermissionKey row={row} labels={labels} />
              </div>
              <Space wrap>
                {status(row)}
                {controls(row)}
              </Space>
            </div>
          )}
        </>
      ),
    },
    {
      title: '类型',
      key: 'type',
      hidden: compact,
      width: 62,
      render: (_, row) => type(row),
    },
    {
      title: '路由路径',
      key: 'path',
      hidden: compact || combined,
      ellipsis: true,
      ...searchColumn('路由地址'),
      filteredValue: filters.path ?? null,
      sorter: (a, b) => collator.compare(a.menu.path ?? '', b.menu.path ?? ''),
      render: (_, row) => (row.feature ? null : row.menu.path),
    },
    {
      title: combined ? '路由 / 权限标识' : '权限标识',
      ellipsis: { showTitle: false },
      key: 'permissionName',
      hidden: compact,
      ...searchColumn('权限标识'),
      filteredValue: filters.permissionName ?? null,
      render: (_, row) =>
        combined && !row.feature ? (
          <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
            <span
              title={row.menu.path ?? undefined}
              style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}
            >
              {row.menu.path}
            </span>
            <PermissionKey row={row} labels={labels} iconOnly />
          </div>
        ) : (
          <PermissionKey row={row} labels={labels} />
        ),
    },
    {
      title: '排序',
      key: 'orderNo',
      hidden: compact,
      width: 92,
      ...searchColumn('排序值'),
      filteredValue: filters.orderNo ?? null,
      sorter: (a, b) =>
        (a.feature?.orderNo ?? a.menu.orderNo) -
        (b.feature?.orderNo ?? b.menu.orderNo),
      render: (_, row) => row.feature?.orderNo ?? row.menu.orderNo,
    },
    {
      title: '状态',
      key: 'isEnabled',
      hidden: compact,
      width: 74,
      filters: [
        { text: '本项启用', value: 'true' },
        { text: '本项停用', value: 'false' },
        { text: '上级停用', value: 'ancestor' },
        { text: '隐藏', value: 'hidden' },
      ],
      filteredValue: filters.isEnabled ?? null,

      render: (_, row) => status(row),
    },
    {
      title: '操作',
      key: 'actions',
      hidden:
        compact ||
        (!actions.onAuthorize &&
          !actions.canCreateMenus &&
          !actions.canUpdateMenus &&
          !actions.canDeleteMenus),
      width: actions.onAuthorize ? 244 : 188,
      fixed: 'end',
      render: (_, row) => controls(row),
    },
  ];
}
