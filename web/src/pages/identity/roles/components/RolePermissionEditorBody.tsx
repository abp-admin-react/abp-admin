import {
  ArrowRightOutlined,
  DownCircleOutlined,
  DownOutlined,
  InfoCircleOutlined,
  LinkOutlined,
  RightOutlined,
  SearchOutlined,
  UpCircleOutlined,
  WarningOutlined,
} from '@ant-design/icons';
import { Button, Checkbox, Empty, Input, Segmented, Tooltip } from 'antd';
import { type ReactNode, useEffect, useId, useMemo, useState } from 'react';
import type {
  PermissionGrantInfo,
  PermissionGroup,
  RolePermissionUsage,
} from '@/abp/permissions';
import {
  buildPermissionIndex,
  entryStatus,
  type PermissionRow,
} from './rolePermissionIndex';
import type { PermissionLocation } from './rolePermissionNavigation';
import { useStyles } from './rolePermissionStyles';

type PermissionUpdate = { name: string; isGranted: boolean };

type Props = {
  groups: PermissionGroup[];
  navigation: PermissionLocation[];
  initialMenuId?: string;
  initialPermissionName?: string;
  usages?: ReadonlyMap<string, RolePermissionUsage>;
  fallbackDescription?: (name: string) => string | undefined;
  children?: ReactNode;
  changes: ReadonlyMap<string, boolean>;
  readOnly?: boolean;
  disabled: boolean;
  onChange: (updates: PermissionUpdate[]) => void;
};

type Filter = 'all' | 'granted' | 'pending' | 'unbound';

function branchPaths(nodes: PermissionLocation[]) {
  const paths = new Map<string, string[]>();
  function visit(node: PermissionLocation, parents: string[]) {
    const path = [...parents, node.id];
    paths.set(node.id, path);
    for (const child of node.children) visit(child, path);
  }
  for (const node of nodes) visit(node, []);
  return paths;
}

export default function RolePermissionEditorBody({
  groups,
  navigation: tree,
  initialMenuId,
  initialPermissionName,
  usages,
  fallbackDescription,
  children: guidance,
  changes,
  readOnly = false,
  disabled,
  onChange,
}: Props) {
  const { styles } = useStyles();
  const id = useId();
  const [query, setQuery] = useState('');
  const [showDetails, setShowDetails] = useState(false);
  const [filter, setFilter] = useState<Filter>('all');
  const { groupsByName, allRows, byName, shared, visibilityRefs, locations } =
    useMemo(
      () => buildPermissionIndex(groups, tree, usages),
      [groups, tree, usages],
    );
  const paths = useMemo(() => branchPaths(tree), [tree]);
  const selections = useMemo(() => {
    const branches = new Map<
      string,
      { all: PermissionGrantInfo[]; batch: PermissionGrantInfo[] }
    >();
    function collect(node: PermissionLocation): PermissionGrantInfo[] {
      if (!node.menu) return [];
      const items = (node.group?.permissions ?? []).filter(
        ({ isEditable }) => readOnly || isEditable !== false,
      );
      for (const child of node.children) items.push(...collect(child));
      branches.set(node.id, {
        all: items,
        batch: readOnly
          ? items
          : items.filter(({ name }) => !usages?.get(name)?.individualOnly),
      });
      return items;
    }
    for (const node of tree) collect(node);
    const roots = tree.flatMap((node) => branches.get(node.id)?.batch ?? []);
    const hasIndividual = tree.some((node) => {
      const group = branches.get(node.id);
      return group && group.all.length > group.batch.length;
    });
    return { branches, roots, hasIndividual };
  }, [tree, usages, readOnly]);
  const [target, setTarget] = useState<
    { id: string; fromMenu: boolean; action?: string } | undefined
  >(() => {
    if (!initialMenuId) return;
    const owner =
      initialPermissionName && shared.get(initialPermissionName)?.[0];
    return {
      id: owner ? owner.id : initialMenuId,
      fromMenu: true,
      action: initialPermissionName,
    };
  });
  const missingTarget =
    target &&
    (target.fromMenu
      ? target.action
        ? !shared
            .get(target.action)
            ?.some((location) => location.id === initialMenuId)
        : !locations.some((node) => node.menu && node.id === target.id)
      : !paths.has(target.id));
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(() => {
    if (!target) {
      if (paths.size <= 8) return new Set();
      const open = new Set(
        tree.filter((node) => node.children.length).map((node) => node.id),
      );
      return new Set([...paths.keys()].filter((key) => !open.has(key)));
    }
    const opened = missingTarget ? [] : (paths.get(target.id) ?? []);
    return new Set([...paths.keys()].filter((key) => !opened.includes(key)));
  });
  useEffect(() => {
    if (!target || missingTarget) return;
    const checkbox = target.action
      ? document.getElementById(
          `${id}-permission-${encodeURIComponent(target.action)}`,
        )
      : null;
    const element = checkbox?.matches(':disabled')
      ? checkbox.closest<HTMLElement>('[data-target=true]')
      : (checkbox ??
        document.getElementById(`${id}-node-${encodeURIComponent(target.id)}`));
    element?.scrollIntoView?.({ block: 'nearest' });
    element?.focus({ preventScroll: true });
  }, [target, id, missingTarget]);

  const terms = query.trim().toLowerCase().split(/\s+/).filter(Boolean);
  const filtering = terms.length > 0 || filter !== 'all';
  const unboundCount = allRows.length - shared.size;
  const showUnbound = unboundCount > 0;
  const filterOptions: { value: Filter; label: string }[] = [
    {
      value: 'all',
      label: !terms.length && tree.some((node) => node.menu) ? '菜单' : '全部',
    },
    { value: 'granted', label: '已授权' },
  ];
  if (!readOnly) filterOptions.push({ value: 'pending', label: '本次改动' });
  if (showUnbound)
    filterOptions.push({
      value: 'unbound',
      label: `未关联菜单（${unboundCount}）`,
    });
  const planned = (permission: PermissionGrantInfo) =>
    changes.get(permission.name) ?? permission.isGranted;
  const matches = (text: string) => terms.every((term) => text.includes(term));
  const inFilter = ({ permission }: PermissionRow) =>
    filter === 'pending'
      ? changes.has(permission.name)
      : filter === 'granted'
        ? permission.isGranted
        : filter !== 'unbound' || !shared.has(permission.name);
  const candidates = filter === 'all' ? allRows : allRows.filter(inFilter);
  const directMatches = terms.length
    ? candidates.filter(({ path, permission }) =>
        matches(
          [
            path,
            permission.name,
            permission.displayName,
            ...(shared.get(permission.name) ?? []).map((ref) => ref.path),
          ]
            .join(' ')
            .toLowerCase(),
        ),
      )
    : candidates;
  const matchingEntries =
    filter === 'all' && terms.length
      ? locations.filter(
          (node) =>
            node.menu &&
            !node.group.permissions.length &&
            matches(node.path.toLowerCase()),
        )
      : [];
  const results =
    terms.length && !directMatches.length && !matchingEntries.length
      ? candidates.filter((row) => matches(row.searchText))
      : directMatches;

  function toggle(key: string) {
    setCollapsed((before) => {
      const after = new Set(before);
      if (after.has(key)) after.delete(key);
      else after.add(key);
      return after;
    });
  }

  function jumpTo(key: string, action?: string) {
    setQuery('');
    setFilter('all');
    setTarget({ id: key, fromMenu: false, action });
    setCollapsed((before) => {
      const after = new Set(before);
      for (const part of paths.get(key) ?? []) after.delete(part);
      for (const row of groupsByName.get(key)?.rows ?? [])
        after.delete(`action:${row.permission.name}`);
      return after;
    });
  }

  function changeFilter(value: Filter) {
    setFilter(value);
    if (value === 'pending' || value === 'unbound') setQuery('');
  }

  function selectGroup(
    items: PermissionGrantInfo[],
    label: string,
    caption?: string,
  ) {
    if (!items.length) return null;
    const count = items.filter(planned).length;
    const full = count === items.length;
    return (
      <Checkbox
        className={styles.groupCheck}
        aria-label={label}
        title={
          readOnly
            ? `已授权 ${count} / ${items.length}，仅供查看`
            : `${full ? '取消选择' : '全选'}可批量修改的 ${items.length} 项，不含仅单选及锁定项`
        }
        checked={full}
        indeterminate={count > 0 && !full}
        disabled={disabled || readOnly}
        onChange={(event) => {
          if (disabled || readOnly) return;
          const isGranted = event.target.checked;
          onChange(
            items
              .filter((permission) => planned(permission) !== isGranted)
              .map(({ name }) => ({ name, isGranted })),
          );
        }}
      >
        {caption}
      </Checkbox>
    );
  }

  function renderPermission(row: PermissionRow) {
    const { permission, children } = row;
    const { name, displayName } = permission;
    const isEditable = !readOnly && permission.isEditable !== false;
    const label = displayName || name;
    const current = !filtering && !missingTarget && target?.action === name;
    const detailsId = `${id}-details-${encodeURIComponent(name)}`;
    const action = `action:${name}`;
    const expandable = !filtering && children.length > 0;
    const expanded = expandable && !collapsed.has(action);
    const usage = usages?.get(name);
    const individualOnly = isEditable && usage?.individualOnly;
    const description = usage?.description || fallbackDescription?.(name);
    const [owner, ...alsoUsedBy] = shared.get(name) ?? [];
    const sharedHint = alsoUsedBy.length
      ? `共用页面 · ${alsoUsedBy.map((ref) => ref.path).join('、')}`
      : undefined;
    const parent =
      permission.parentName && byName.get(permission.parentName)?.permission;
    const warning =
      parent && planned(permission) && !planned(parent)
        ? `本角色未选「${parent.displayName || parent.name}」`
        : undefined;
    const help = [
      description,
      isEditable === false && '不可修改',
      individualOnly && '仅单选，批量授予或撤销不会改变此项',
      sharedHint,
      warning,
    ]
      .filter(Boolean)
      .join(' ');
    return (
      <li key={name} className={styles.operation} data-branch={expandable}>
        <div
          className={styles.item}
          data-target={current}
          tabIndex={current && isEditable === false ? -1 : undefined}
        >
          {expandable && (
            <button
              type="button"
              className={styles.toggle}
              aria-label={`${expanded ? '折叠' : '展开'}${label}子权限`}
              aria-expanded={expanded}
              aria-controls={`${detailsId}-children`}
              onClick={() => toggle(action)}
            >
              {expanded ? <DownOutlined /> : <RightOutlined />}
            </button>
          )}
          <Checkbox
            id={`${id}-permission-${encodeURIComponent(name)}`}
            className={styles.checkbox}
            aria-describedby={help ? detailsId : undefined}
            name={name}
            checked={planned(permission)}
            disabled={disabled || isEditable === false}
            onChange={(event) =>
              onChange([{ name, isGranted: event.target.checked }])
            }
          >
            <span
              className={readOnly ? styles.readOnlyLabel : undefined}
              title={description || undefined}
            >
              {label}
            </span>
          </Checkbox>
          {individualOnly && (
            <span className={styles.summary} title="批量授予或撤销不会改变此项">
              仅单选
            </span>
          )}
          {help && (
            <span hidden id={detailsId}>
              {help}
            </span>
          )}
          {sharedHint && !showDetails && (
            <Tooltip title={sharedHint} trigger={['hover', 'focus', 'click']}>
              <button
                type="button"
                className={styles.toggle}
                aria-label={sharedHint}
              >
                <LinkOutlined />
              </button>
            </Tooltip>
          )}
          {warning && !showDetails && (
            <Tooltip title={warning} trigger={['hover', 'focus', 'click']}>
              <button
                type="button"
                className={styles.warning}
                aria-label={warning}
              >
                <WarningOutlined />
              </button>
            </Tooltip>
          )}
          {filter === 'pending' && (
            <span className={styles.summary}>
              {changes.get(name) ? '新增' : '撤销'}
            </span>
          )}
        </div>
        {(filtering || showDetails) && (
          <div className={styles.details}>
            {filtering && owner && (
              <Button
                size="small"
                type="link"
                onClick={() => jumpTo(owner.id, name)}
              >
                {row.path}
              </Button>
            )}
            {filtering && !owner && <span>{row.path} · 未关联菜单</span>}
            {showDetails && description && <span>{description}</span>}
            {showDetails && warning && (
              <span className={styles.warning}>{warning}</span>
            )}
            {showDetails && sharedHint && <span>{sharedHint}</span>}
            {showDetails &&
              visibilityRefs.get(name)?.map((ref) => {
                if (!filtering && ref.id === owner?.id) return null;
                const visibility = locations.find(
                  (node) => node.id === ref.id,
                )?.visibility;
                const before = entryStatus(visibility, byName);
                const after = entryStatus(visibility, byName, changes);
                return (
                  <span key={ref.id}>
                    {ref.path} · {before !== after && `${before} → `}
                    {after}
                  </span>
                );
              })}
          </div>
        )}
        {expandable && (
          <ul
            className={styles.operations}
            id={`${detailsId}-children`}
            hidden={!expanded}
          >
            {expanded && children.map(renderPermission)}
          </ul>
        )}
      </li>
    );
  }

  function renderReference(name: string) {
    const permission = byName.get(name)?.permission;
    const owner = shared.get(name)?.[0];
    if (!permission) return null;
    const label = permission.displayName || name;
    return (
      <li key={name} className={styles.reference}>
        <Button
          size="small"
          type="link"
          onClick={() => {
            if (owner) return jumpTo(owner.id, name);
            setFilter('unbound');
            setQuery(label);
          }}
          aria-label={`查看${label.replace(/^查看/, '')}的授权位置`}
          title={owner?.path ?? '未关联菜单'}
        >
          {label}
          {showDetails && (planned(permission) ? ' · 已选' : ' · 未选')}
          <ArrowRightOutlined />
        </Button>
      </li>
    );
  }

  function renderLocation(node: PermissionLocation) {
    const group = groupsByName.get(node.id);
    if (!group) return null;
    const { rows, roots, entryNames } = group;
    const { requiredPermissionName: required, anyPermissionNames: any = [] } =
      node.visibility ?? {};
    const ownEntries = rows.filter(({ permission }) =>
      entryNames.has(permission.name),
    );
    const operations = new Map(roots.map((row) => [row.permission.name, row]));
    const references =
      showDetails || !operations.size ? node.references : undefined;
    const ordered = new Set([
      ...(node.operationOrder ?? []).filter(
        (name) => operations.has(name) || references?.includes(name),
      ),
      ...operations.keys(),
      ...(references ?? []),
    ]);
    if (showDetails || (!ordered.size && !node.children.length)) {
      for (const name of entryNames)
        if (!ownEntries.some(({ permission }) => permission.name === name))
          ordered.add(name);
    }
    const names = (keys: string[]) =>
      keys
        .map((name) => byName.get(name)?.permission.displayName || '权限不可用')
        .join('、');

    return (
      <>
        {showDetails &&
          (required ||
            any.length > 0 ||
            node.visibility?.hasOtherConditions) && (
            <div className={styles.details}>
              {required && <span>必选 · {names([required])}</span>}
              {any.length > 0 && !any.includes(required ?? '') && (
                <span>任选一项 · {names(any)}</span>
              )}
              {node.visibility?.hasOtherConditions && (
                <span>菜单另有显示条件</span>
              )}
            </div>
          )}
        {ordered.size > 0 && (
          <ul className={styles.operations} data-verbose={showDetails}>
            {[...ordered].map((name) => {
              const row = operations.get(name);
              return row ? renderPermission(row) : renderReference(name);
            })}
          </ul>
        )}
      </>
    );
  }

  function renderNode(node: PermissionLocation) {
    const { id: key, title, children, visibility } = node;
    const group = groupsByName.get(key);
    const rows = group?.rows ?? [];
    const selection = selections.branches.get(key);
    const items = selection?.batch ?? [];
    const selectable = selection?.all ?? rows.map((row) => row.permission);
    const count = selectable.filter(planned).length;
    const total = selectable.length;
    const changed = selectable.some((permission) =>
      changes.has(permission.name),
    );
    const expanded = !collapsed.has(key);
    const saved = entryStatus(visibility, byName);
    const status = entryStatus(visibility, byName, changes);
    const current = !missingTarget && target?.id === key;
    const nodeId = `${id}-node-${encodeURIComponent(key)}`;
    const single =
      !showDetails &&
      (!target?.fromMenu || (!missingTarget && key === target.id)) &&
      !children.length &&
      rows.length === 1 &&
      (rows[0].permission.displayName === title ||
        rows[0].permission.displayName?.startsWith(`${title}（`));
    if (single) {
      return (
        <li key={key} className={styles.node} data-current={current}>
          <fieldset
            className={styles.contents}
            aria-label={node.path}
            id={nodeId}
            tabIndex={-1}
          >
            {renderLocation(node)}
          </fieldset>
        </li>
      );
    }
    return (
      <li
        key={key}
        className={styles.node}
        data-catalog={children.length > 0}
        data-current={current}
      >
        <h3 className={styles.heading} aria-label={node.path}>
          {selectGroup(items, `选择${node.path}下的权限`)}
          <button
            type="button"
            className={styles.branch}
            id={nodeId}
            onClick={() => {
              if (missingTarget) setTarget(undefined);
              toggle(key);
            }}
            aria-current={current ? 'true' : undefined}
            aria-controls={expanded ? `${nodeId}-items` : undefined}
            aria-expanded={expanded}
            aria-label={
              total && rows.length
                ? `${title}，${changed ? '已选' : '已授权'} ${count} 项，共 ${total} 项${changed ? '，含本次改动' : ''}${status ? `，入口条件${status}` : ''}`
                : title
            }
          >
            {expanded ? <DownOutlined /> : <RightOutlined />}
            <span>{title}</span>
            {showDetails && status && status !== '未设入口权限' && (
              <span className={styles.summary}>
                {saved !== status && `${saved} → `}
                {status}
              </span>
            )}
            {selection && total > items.length && (
              <span className={styles.summary}>
                {total - items.length} 项需单选
              </span>
            )}
            {total > 0 ? (
              <span className={styles.count} data-changed={changed}>
                {count} / {total}
              </span>
            ) : node.references?.length ? (
              <span className={styles.count}>共用权限</span>
            ) : null}
          </button>
        </h3>
        {expanded && (
          <fieldset
            id={`${nodeId}-items`}
            aria-label={node.path}
            className={styles.contents}
          >
            {renderLocation(node)}
            {children.length > 0 && (
              <ul className={styles.tree}>{children.map(renderNode)}</ul>
            )}
          </fieldset>
        )}
      </li>
    );
  }
  if (!allRows.length)
    return (
      <Empty
        image={Empty.PRESENTED_IMAGE_SIMPLE}
        description="没有可配置的权限"
      />
    );
  return (
    <div className={styles.editor}>
      <form
        aria-label="功能权限筛选"
        className={styles.filters}
        data-unbound={showUnbound}
        onSubmit={(event) => event.preventDefault()}
      >
        <Input
          id={`${id}-query`}
          aria-label="搜索权限"
          name="permissionSearch"
          type="search"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          placeholder="搜索菜单、权限名称或代码"
          prefix={<SearchOutlined aria-hidden />}
          allowClear
          autoCapitalize="none"
          autoCorrect="off"
          spellCheck={false}
        />
        <Segmented<Filter>
          aria-label="权限筛选"
          name={`${id}-filter`}
          classNames={{ label: styles.filterLabel }}
          size={showUnbound ? 'small' : 'middle'}
          options={filterOptions}
          value={filter}
          onChange={changeFilter}
        />
        <div className={styles.toolbar}>
          <Button
            type={showDetails ? 'primary' : 'text'}
            aria-pressed={showDetails}
            aria-label="权限说明"
            title={showDetails ? '隐藏权限说明' : '显示权限说明'}
            icon={<InfoCircleOutlined />}
            onClick={() => setShowDetails(!showDetails)}
          >
            <span className={styles.detailsLabel}>权限说明</span>
          </Button>
          {filtering && (
            <Button
              type="link"
              size="small"
              onClick={() => {
                setQuery('');
                setFilter('all');
              }}
            >
              返回权限树
            </Button>
          )}
        </div>
      </form>
      {guidance}
      <section
        aria-label="功能权限"
        className={styles.pane}
        key={filtering ? 'filtered' : 'tree'}
      >
        {filtering || (!tree.length && !missingTarget) ? (
          results.length || (filter === 'all' && matchingEntries.length) ? (
            <ul className={styles.results}>
              {filter === 'all' &&
                matchingEntries.map((entry) => (
                  <li key={entry.id}>
                    <Button type="link" onClick={() => jumpTo(entry.id)}>
                      查看入口 · {entry.path}
                    </Button>
                  </li>
                ))}
              {results.map(renderPermission)}
            </ul>
          ) : (
            <Empty
              image={Empty.PRESENTED_IMAGE_SIMPLE}
              description={
                filter === 'pending' && !changes.size
                  ? '还没有改动'
                  : '没有符合条件的权限'
              }
            />
          )
        ) : (
          <>
            {missingTarget && (
              <p className={styles.warning}>
                此菜单没有可定位的权限，请展开其他菜单或搜索功能。
              </p>
            )}
            <div className={styles.treeTools}>
              {tree.length > 1 &&
                !target?.fromMenu &&
                selectGroup(selections.roots, '全选菜单权限', '全选菜单权限')}
              {selections.hasIndividual && (
                <span className={styles.summary}>批量操作不含仅单选项</span>
              )}
              <Button
                type="text"
                size="small"
                aria-expanded={collapsed.size === 0}
                icon={
                  collapsed.size ? (
                    <DownCircleOutlined aria-hidden />
                  ) : (
                    <UpCircleOutlined aria-hidden />
                  )
                }
                onClick={() => {
                  if (collapsed.size) {
                    setCollapsed(new Set());
                    setTarget(undefined);
                  } else setCollapsed(new Set(paths.keys()));
                }}
              >
                {collapsed.size ? '全部展开' : '全部收起'}
              </Button>
            </div>
            <ul className={styles.tree} aria-label="功能权限菜单">
              {tree.map(renderNode)}
            </ul>
          </>
        )}
      </section>
    </div>
  );
}
