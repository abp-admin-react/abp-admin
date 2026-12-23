import type {
  PermissionGrantInfo,
  PermissionGroup,
  RoleMenuVisibility,
  RolePermissionMenu,
  RolePermissionUsage,
} from '@/abp/permissions';
import {
  type PermissionLocation,
  permissionLocations,
} from './rolePermissionNavigation';

export type PermissionRow = {
  permission: PermissionGrantInfo;
  path: string;
  searchText: string;
  children: PermissionRow[];
};

function indexPermissions(
  node: PermissionLocation & { group: PermissionGroup },
) {
  const { group, visibility } = node;
  const entryNames = new Set(visibility?.anyPermissionNames);
  if (visibility?.requiredPermissionName)
    entryNames.add(visibility.requiredPermissionName);
  const groupsByParent = new Map<string | undefined, PermissionGrantInfo[]>();
  const permissionNames = new Set(group.permissions.map(({ name }) => name));
  const groupLabel = node.path || group.displayName || group.name;
  const rows: PermissionRow[] = [];
  const roots: PermissionRow[] = [];
  const visited = new Set<string>();

  for (const permission of group.permissions) {
    const parent =
      !node.menu &&
      permission.parentName &&
      permissionNames.has(permission.parentName) &&
      !entryNames.has(permission.parentName) &&
      !entryNames.has(permission.name)
        ? permission.parentName
        : undefined;
    const siblings = groupsByParent.get(parent) ?? [];
    siblings.push(permission);
    groupsByParent.set(parent, siblings);
  }

  function append(
    permission: PermissionGrantInfo,
    ancestors: string[],
    destination: PermissionRow[],
  ) {
    if (visited.has(permission.name)) return;
    visited.add(permission.name);
    const path = ancestors.join(' › ');
    const row: PermissionRow = {
      permission,
      path,
      searchText: [path, group.name, permission.displayName, permission.name]
        .join(' ')
        .toLowerCase(),
      children: [],
    };
    destination.push(row);
    rows.push(row);
    for (const child of groupsByParent.get(permission.name) ?? []) {
      append(
        child,
        [...ancestors, permission.displayName || permission.name],
        row.children,
      );
    }
  }

  for (const permission of [
    ...(groupsByParent.get(undefined) ?? []),
    ...group.permissions,
  ]) {
    append(permission, [groupLabel], roots);
  }

  return {
    group,
    location: groupLabel,
    rows,
    entryNames,
    roots,
  };
}

export function buildPermissionIndex(
  groups: PermissionGroup[],
  navigation: PermissionLocation[],
  usages?: ReadonlyMap<string, RolePermissionUsage>,
) {
  const locations = permissionLocations(navigation);
  const groupRows = locations.map(indexPermissions);
  const groupsByName = new Map(
    groupRows.map((row) => [row.group.name, row] as const),
  );
  const byName = new Map<string, PermissionRow>();
  const shared = new Map<string, { id: string; path: string }[]>();
  const visibilityRefs = new Map<string, { id: string; path: string }[]>();
  for (const { group, rows, location } of groupRows) {
    for (const row of rows) {
      const { name } = row.permission;
      byName.set(name, row);
      shared.set(name, [{ id: group.name, path: location }]);
    }
  }

  for (const group of groups) {
    for (const permission of group.permissions) {
      const { name } = permission;
      const usage = usages?.get(name);
      const path = [group.displayName || group.name, usage?.section]
        .filter((part, index, values) => part && values.indexOf(part) === index)
        .join(' › ');
      const row = byName.get(name) ?? { permission, path, children: [] };
      byName.set(name, {
        ...row,
        searchText: [
          row.path,
          path,
          group.name,
          permission.displayName,
          name,
          usage?.description,
        ]
          .join(' ')
          .toLowerCase(),
      });
    }
  }

  for (const { id, path, references } of locations) {
    for (const name of references ?? []) shared.get(name)?.push({ id, path });
    for (const name of groupsByName.get(id)?.entryNames ?? []) {
      const refs = visibilityRefs.get(name) ?? [];
      refs.push({ id, path });
      visibilityRefs.set(name, refs);
    }
  }

  return {
    allRows: [...byName.values()],
    byName,
    shared,
    visibilityRefs,
    locations,
    groupsByName,
  };
}

export function entryStatus(
  visibility: RoleMenuVisibility | undefined,
  byName: ReadonlyMap<string, PermissionRow>,
  changes?: ReadonlyMap<string, boolean>,
) {
  if (!visibility) return;
  const { requiredPermissionName: required, anyPermissionNames: any } =
    visibility;
  if (
    visibility.hasOtherConditions ||
    (required && !byName.has(required)) ||
    any.some((name) => !byName.has(name))
  )
    return '另有显示条件';
  if (!required && !any.length) return '未设入口权限';
  const granted = (name: string) =>
    changes?.get(name) ?? byName.get(name)?.permission.isGranted;
  return (!required || granted(required)) && (!any.length || any.some(granted))
    ? '已满足'
    : '未满足';
}

export function affectedMenus(
  menus: RolePermissionMenu[] | undefined,
  pending: ReadonlyMap<string, boolean>,
) {
  const affected: string[] = [];
  const changed = (name: string) => pending.has(name);
  function visit(menu: RolePermissionMenu, ancestors: string[]) {
    const assigned = menu.permissionNames.filter(changed);
    const rule = menu.visibility;
    const required = rule?.requiredPermissionName;
    if (
      assigned.length ||
      (required && changed(required)) ||
      rule?.anyPermissionNames.some(changed)
    ) {
      affected.push(
        JSON.stringify([
          ancestors,
          menu.id,
          menu.path,
          menu.title,
          assigned.sort(),
          menu.primaryPermissionNames?.filter(changed).sort(),
          required,
          rule?.anyPermissionNames.slice().sort(),
          rule?.hasOtherConditions,
        ]),
      );
    }
    const path = [...ancestors, menu.id];
    for (const child of menu.children) visit(child, path);
  }
  for (const menu of menus ?? []) visit(menu, []);
  return affected.sort().join('\n');
}
