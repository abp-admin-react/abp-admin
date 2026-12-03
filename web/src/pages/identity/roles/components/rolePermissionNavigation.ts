import { describeMenuItem, splitPinnedMenuItems } from '@/abp/menuPresentation';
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
  group?: PermissionGroup;
  children: PermissionLocation[];
};

export function buildPermissionNavigation(
  groups: PermissionGroup[],
  menus: RolePermissionMenu[] | undefined,
  label: (locale: string, fallback: string) => string,
  chainEnabled: boolean | undefined,
  pinSidebarMenus: boolean,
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
  if (!menus && !usages) return original.map(fromGroup);

  const bindings = new Map<string, Set<string>>();
  function index(items: RolePermissionMenu[]) {
    for (const item of items) {
      if (item.path != null && !isSafeMenuPath(item.path)) continue;
      for (const name of item.permissionNames) {
        const destinations = bindings.get(name) ?? new Set<string>();
        destinations.add(item.id);
        bindings.set(name, destinations);
      }
      index(item.children);
    }
  }
  index(menus ?? []);

  const parents = new Map(
    original.flatMap(({ permissions }) =>
      permissions.map(({ name, parentName }) => [name, parentName] as const),
    ),
  );
  const assigned = new Map<string, PermissionGroup['permissions']>();
  const sections = new Map<
    string,
    { source: PermissionGroup; group: PermissionGroup }
  >();
  const sectionOwners = new Map<string, string[]>();
  for (const group of original) {
    for (const permission of group.permissions) {
      const usage = usages?.get(permission.name);
      const ancestors = new Set<string>();
      let name: string | undefined = permission.name;
      let destinations = bindings.get(name);
      // 新接口已经解析完整菜单归属，旧接口只提供导航条件。
      while (!usages && !destinations && name && !ancestors.has(name)) {
        ancestors.add(name);
        name = parents.get(name);
        destinations = name ? bindings.get(name) : undefined;
      }
      if (!destinations) {
        const key = usage?.section
          ? `section:${JSON.stringify([group.name, usage.section])}`
          : `group:${group.name}`;
        let section = sections.get(key);
        if (!section) {
          const owner = group.displayName || group.name;
          const title = usage?.section || owner;
          section = {
            source: group,
            group: { name: key, displayName: title, permissions: [] },
          };
          sections.set(key, section);
          const owners = sectionOwners.get(title) ?? [];
          owners.push(owner);
          sectionOwners.set(title, owners);
        }
        section.group.permissions.push(permission);
        continue;
      }
      for (const id of destinations) {
        const permissions = assigned.get(id) ?? [];
        permissions.push(permission);
        assigned.set(id, permissions);
      }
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
        const permissions = assigned.get(item.id);
        if (!permissions && !children.length) return [];
        return [
          {
            id: item.id,
            title,
            icon: item.icon,
            menu: true,
            path: titles.join(' › '),
            group: permissions
              ? { name: item.id, displayName: title, permissions }
              : undefined,
            children,
          },
        ];
      });
  }

  const { regular, pinned } = splitPinnedMenuItems(menus ?? []);
  const navigation = build(
    pinSidebarMenus ? [...regular, ...pinned] : (menus ?? []),
  );
  for (const { source, group } of sections.values()) {
    // 不同模块可以使用相同译名；分别保留授权边界，并在发生重名时标明来源。
    const owners = sectionOwners.get(group.displayName) ?? [];
    if (owners.length > 1) {
      const label = source.displayName || source.name;
      const owner =
        label !== group.displayName &&
        owners.indexOf(label) === owners.lastIndexOf(label)
          ? label
          : source.name;
      group.displayName = `${group.displayName}（${owner}）`;
    }
    navigation.push(fromGroup(group));
  }
  return navigation;
}

export function permissionLocations(
  navigation: PermissionLocation[],
): (PermissionLocation & { group: PermissionGroup })[] {
  return navigation.flatMap((node) => [
    ...(node.group ? [{ ...node, group: node.group }] : []),
    ...permissionLocations(node.children),
  ]);
}
