import type { TableProps } from 'antd';
import {
  MENU_TYPE,
  type MenuTreeDto,
  type PermissionOptionDto,
} from '@/abp/menus';

export type MenuFilters = Parameters<
  NonNullable<TableProps<MenuRow>['onChange']>
>[1];

type PageReference = { id: string; title: string };

export interface MenuRow {
  menu: MenuTreeDto;
  feature?: {
    name: string;
    label: string;
    orderNo: number;
    pages: PageReference[];
  };
  disabledAncestor?: string;
  children?: MenuRow[];
}

export const menuRowKey = (row: MenuRow) =>
  row.feature ? `${row.menu.id}:${row.feature.name}` : row.menu.id;

export function menuPermissions(menu: MenuTreeDto): string[] {
  const any = menu.anyPermissionNames ?? [];
  return menu.permissionName ? [menu.permissionName, ...any] : any;
}

export function permissionLabels(options: PermissionOptionDto[]) {
  const byName = new Map(options.map((item) => [item.name, item.displayName]));
  const labels = new Map<string, string>();
  const counts = new Map<string, number>();
  for (const { name, displayName, parentName } of options) {
    const parent = parentName && byName.get(parentName);
    const label =
      parent && displayName !== name && !displayName?.startsWith(parent)
        ? `${parent} · ${displayName}`
        : displayName || name;
    labels.set(name, label);
    counts.set(label, (counts.get(label) ?? 0) + 1);
  }
  for (const [name, label] of labels) {
    if ((counts.get(label) ?? 0) > 1) labels.set(name, `${label}（${name}）`);
  }
  return labels;
}

function featurePages(tree: MenuTreeDto[]) {
  const pages = new Map<string, PageReference[]>();
  function visit(items: MenuTreeDto[], ancestors: string[]) {
    for (const menu of items) {
      const path = [...ancestors, menu.title];
      if (menu.type === MENU_TYPE.Menu) {
        for (const name of new Set(
          menu.availableButtonNames ?? menu.pagePermissionNames,
        )) {
          const titles = pages.get(name) ?? [];
          titles.push({ id: menu.id, title: path.join(' › ') });
          pages.set(name, titles);
        }
      }
      visit(menu.children, path);
    }
  }
  visit(tree, []);
  return pages;
}

export function queryMenuTree(
  tree: MenuTreeDto[],
  keyword: string,
  filters: MenuFilters,
  labels?: ReadonlyMap<string, string>,
) {
  const term = keyword.trim().toLocaleLowerCase();
  const contains = (value: string | null | undefined, text: string) =>
    (value ?? '').toLocaleLowerCase().includes(text);
  const title = String(filters.title?.[0] ?? '').toLocaleLowerCase();
  const path = String(filters.path?.[0] ?? '').toLocaleLowerCase();
  const permission = String(
    filters.permissionName?.[0] ?? '',
  ).toLocaleLowerCase();
  const order = String(filters.orderNo?.[0] ?? '');
  const branchKeys: string[] = [];
  const pages = featurePages(tree);
  const disabledBranches = new Map<string, string>();
  function matches({ menu, disabledAncestor, feature }: MenuRow) {
    const permissions = (
      feature ? [feature.name] : menuPermissions(menu)
    ).flatMap((name) => [name, labels?.get(name)]);
    return (
      (!term ||
        [menu.title, menu.name, menu.path, ...permissions].some((text) =>
          contains(text, term),
        )) &&
      (!title || contains(feature?.label ?? menu.title, title)) &&
      (!path || contains(menu.path, path)) &&
      (!permission ||
        permissions.some((value) => contains(value, permission))) &&
      (!order || String(feature?.orderNo ?? menu.orderNo) === order) &&
      (!filters.type?.length ||
        filters.type.includes(feature ? 'button' : menu.type)) &&
      (!filters.isEnabled?.length ||
        filters.isEnabled.includes(String(menu.isEnabled)) ||
        (disabledAncestor && filters.isEnabled.includes('ancestor')) ||
        (menu.isHide && filters.isEnabled.includes('hidden')))
    );
  }
  function visit(nodes: MenuTreeDto[], disabledAncestor?: string): MenuRow[] {
    const rows: MenuRow[] = [];
    for (const menu of nodes) {
      const blockedBy = menu.isEnabled ? disabledAncestor : menu.title;
      if (blockedBy) disabledBranches.set(menu.id, blockedBy);
      const children = visit(menu.children, blockedBy);
      if (menu.type === MENU_TYPE.Menu) {
        for (const [index, name] of [
          ...new Set(menu.pagePermissionNames),
        ].entries()) {
          const feature = {
            name,
            label: labels?.get(name) || name,
            orderNo: index + 1,
            pages: pages.get(name) ?? [],
          };
          const row = { menu, disabledAncestor, feature };
          if (matches(row)) children.push(row);
        }
      }
      if (children.length) {
        branchKeys.push(menu.id);
        rows.push({ menu, disabledAncestor, children });
      } else if (matches({ menu, disabledAncestor })) {
        rows.push({ menu, disabledAncestor });
      }
    }
    return rows;
  }
  const rows = visit(tree);
  return { rows, branchKeys, disabledBranches };
}
