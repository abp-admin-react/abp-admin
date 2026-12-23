import type { MenuDataItem, ProLayoutProps } from '@ant-design/pro-components';
import {
  cloneElement,
  isValidElement,
  type ReactElement,
  type ReactNode,
  useMemo,
  useState,
} from 'react';

type SidebarMenuElement = ReactElement<
  Pick<ProLayoutProps, 'menuData' | 'menuProps'> & {
    matchMenuKeys?: string[];
    mode?: string;
  }
>;

const operationsGroups: Record<string, string[]> = {
  audit: ['audit-logs', 'operation-logs'],
  jobs: ['background-jobs', 'scheduled-jobs'],
  monitoring: ['server-monitor', 'cache-monitor'],
};

export function isLoginWorkspace(item: MenuDataItem) {
  const children = item.children?.filter((child) => !child.hideInMenu);
  return (
    item.templateKey === 'openiddict' &&
    !!children?.length &&
    children.every(
      (child) =>
        child.templateKey === 'identity-sessions' ||
        child.templateKey === 'identity-security-logs',
    )
  );
}

export function compactSidebar(
  items: MenuDataItem[],
  matched: string[] = [],
): MenuDataItem[] {
  return items.flatMap((item): MenuDataItem[] => {
    if (item.hideInMenu) return [];
    if (!item.children?.length || item.hideChildrenInMenu) return [item];
    const children = compactSidebar(item.children, matched);
    if (!children.length)
      return item.path ? [{ ...item, children: undefined }] : [];
    if (isLoginWorkspace({ ...item, children })) {
      const target =
        children.find((child) =>
          matched.includes(child.key ?? child.path ?? ''),
        ) ?? children[0];
      return [
        { ...target, name: item.name, icon: item.icon, locale: item.locale },
      ];
    }
    if (children.length === 1 && (!item.path || item.runtimeMenu)) {
      const child = children[0];
      return [{ ...child, icon: child.icon ?? item.icon }];
    }
    if (item.templateKey === 'system') {
      const direct = children.flatMap((group) => {
        const pair = operationsGroups[group.templateKey];
        if (
          pair &&
          group.locale !== false &&
          group.children?.length === 2 &&
          group.children.every(
            (child) =>
              !child.children?.length && pair.includes(child.templateKey),
          )
        )
          return group.children;
        return [group];
      });
      return [{ ...item, children: direct }];
    }
    return [{ ...item, children }];
  });
}

function getMenuBranches(menuData: MenuDataItem[]) {
  const branches = new Map<string, string[]>();

  function visit(items: MenuDataItem[], ancestors: string[]) {
    for (const item of items) {
      const key = item.key || item.path;
      if (!key) continue;

      if (item.children?.length) {
        const branch = [...ancestors, key];
        branches.set(key, branch);
        visit(item.children, branch);
      } else {
        branches.set(key, ancestors);
      }
    }
  }

  visit(menuData, []);
  return branches;
}

function SidebarMenu({ defaultMenu }: { defaultMenu: SidebarMenuElement }) {
  const { menuData: source = [], matchMenuKeys, menuProps } = defaultMenu.props;
  const menuData = useMemo(
    () => compactSidebar(source, matchMenuKeys),
    [source, matchMenuKeys],
  );
  const branches = useMemo(() => getMenuBranches(menuData), [menuData]);
  const activeKey = matchMenuKeys?.findLast((key) => branches.has(key));
  const [manualOpen, setManualOpen] = useState<{
    activeKey?: string;
    key?: string;
  }>();

  if (manualOpen && manualOpen.activeKey !== activeKey) {
    setManualOpen(undefined);
  }

  const openKey = manualOpen ? manualOpen.key : activeKey;
  const openKeys = (openKey && branches.get(openKey)) || [];

  function handleOpenChange(nextKeys: string[]) {
    const openedKey = nextKeys.find((key) => !openKeys.includes(key));
    const closedIndex = openKeys.findIndex((key) => !nextKeys.includes(key));

    if (openedKey !== undefined || closedIndex !== -1) {
      setManualOpen({ activeKey, key: openedKey ?? openKeys[closedIndex - 1] });
    }
  }

  return (
    <nav aria-label="主菜单">
      {cloneElement(defaultMenu, {
        menuData,
        menuProps:
          defaultMenu.props.mode === 'inline'
            ? { ...menuProps, openKeys, onOpenChange: handleOpenChange }
            : menuProps,
      })}
    </nav>
  );
}

function renderSidebarMenu(defaultMenu: ReactNode) {
  if (
    !isValidElement<SidebarMenuElement['props']>(defaultMenu) ||
    (defaultMenu.props.mode !== 'inline' &&
      defaultMenu.props.mode !== 'vertical')
  ) {
    return defaultMenu;
  }

  return <SidebarMenu defaultMenu={defaultMenu} />;
}

export default renderSidebarMenu;
