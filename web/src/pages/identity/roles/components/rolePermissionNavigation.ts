import { describeMenuItem } from '@/abp/menuPresentation';
import type {
  PermissionGroup,
  RolePermissionMenu,
  RolePermissionUsage,
} from '@/abp/permissions';
import { isSafeMenuPath } from '@/utils/redirect';

export type PermissionLocation = {
  id: string;
  title: string;
  path: string;
  icon?: string | null;
  menu?: true;
  visibility?: RolePermissionMenu['visibility'];
  references?: string[];
  operationOrder?: string[];
  group?: PermissionGroup;
  children: PermissionLocation[];
};

export function buildPermissionNavigation(
  groups: PermissionGroup[],
  menus: RolePermissionMenu[] | undefined,
  label: (locale: string, fallback: string) => string,
  chainEnabled: boolean | undefined,
  usages?: ReadonlyMap<string, RolePermissionUsage>,
) {
  const fromGroup = (group: PermissionGroup): PermissionLocation => ({
    id: group.name,
    title: group.displayName || group.name,
    path: group.displayName || group.name,
    group,
    children: [],
  });
  const original = groups.filter(({ permissions }) => permissions.length);
  if (!menus?.length) return original.map(fromGroup);

  const bindings = new Map<string, Set<string>>();
  const primary = new Map<string, string>();
  const conditions = new Set<string>();
  let hasPrimaryKeys = false;
  function index(items: RolePermissionMenu[]) {
    for (const item of items) {
      if (item.path != null && !isSafeMenuPath(item.path)) continue;
      if (
        item.visibility?.requiredPermissionName ||
        item.visibility?.anyPermissionNames.length
      ) {
        conditions.add(item.id);
      }
      if (item.primaryPermissionNames) {
        hasPrimaryKeys = true;
        const buttons = new Set(item.permissionNames);
        for (const name of item.primaryPermissionNames) {
          if (buttons.has(name)) primary.set(name, item.id);
        }
      }
      for (const name of item.permissionNames) {
        const destinations = bindings.get(name) ?? new Set<string>();
        destinations.add(item.id);
        bindings.set(name, destinations);
      }
      index(item.children);
    }
  }
  index(menus);

  const parents = new Map(
    original.flatMap(({ permissions }) =>
      permissions.map(({ name, parentName }) => [name, parentName] as const),
    ),
  );
  const assigned = new Map<string, PermissionGroup['permissions']>();
  const references = new Map<string, string[]>();
  for (const group of original) {
    for (const permission of group.permissions) {
      const ancestors = new Set<string>();
      let name: string | undefined = permission.name;
      let destinations = bindings.get(name);
      while (
        !hasPrimaryKeys &&
        !usages &&
        !destinations &&
        name &&
        !ancestors.has(name)
      ) {
        ancestors.add(name);
        name = parents.get(name);
        destinations = name ? bindings.get(name) : undefined;
        if (destinations && destinations.size > 1) {
          destinations = undefined;
          break;
        }
      }
      if (!destinations?.size) continue;
      const owner = hasPrimaryKeys
        ? primary.get(permission.name)
        : [...destinations].sort()[0];
      if (!owner) continue;
      for (const id of destinations) {
        if (id === owner) continue;
        const others = references.get(id) ?? [];
        others.push(permission.name);
        references.set(id, others);
      }
      const permissions = assigned.get(owner) ?? [];
      permissions.push(permission);
      assigned.set(owner, permissions);
    }
  }

  function build(
    items: RolePermissionMenu[],
    parentKey = 'menu',
    parents: string[] = [],
  ): PermissionLocation[] {
    return items
      .filter(({ path }) => path == null || isSafeMenuPath(path))
      .flatMap((item, index) => {
        const presentation = describeMenuItem(
          item,
          parentKey,
          index,
          chainEnabled,
        );
        const title = presentation.locale
          ? label(presentation.locale, presentation.title)
          : presentation.title;
        const titles = [...parents, title];
        const children = build(
          item.children,
          presentation.legacyLocaleKey,
          titles,
        );
        const refs = references.get(item.id);
        const permissions =
          assigned.get(item.id) ??
          (refs || conditions.has(item.id) ? [] : undefined);
        if (!permissions && !children.length) return [];
        return [
          {
            id: item.id,
            title,
            icon: item.icon,
            menu: true,
            visibility: item.visibility,
            references: refs,
            operationOrder: item.permissionNames,
            path: titles.join(' › '),
            group: permissions
              ? { name: item.id, displayName: title, permissions }
              : undefined,
            children,
          },
        ];
      });
  }

  return build(menus);
}

export function permissionLocations(
  navigation: PermissionLocation[],
): (PermissionLocation & { group: PermissionGroup })[] {
  return navigation.flatMap((node) => [
    ...(node.group ? [{ ...node, group: node.group }] : []),
    ...permissionLocations(node.children),
  ]);
}
