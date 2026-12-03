import type { MenuDataItem, ProLayoutProps } from '@ant-design/pro-components';
import React, {
  cloneElement,
  isValidElement,
  type ReactElement,
  type ReactNode,
  useMemo,
  useState,
} from 'react';

const pinnedTemplateKeys = ['financial-management', 'administration', 'system'];

type SidebarMenuElement = ReactElement<
  Pick<ProLayoutProps, 'menuData' | 'menuProps'> & {
    matchMenuKeys?: string[];
    mode?: string;
  }
>;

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

function SidebarMenu({
  defaultMenu,
  pinMenus,
}: {
  defaultMenu: SidebarMenuElement;
  pinMenus: boolean;
}) {
  const { menuData = [], matchMenuKeys, menuProps, mode } = defaultMenu.props;
  const branches = useMemo(() => getMenuBranches(menuData), [menuData]);
  // 取最具体的路由匹配，避免同时展开 URL 前缀所属的分支。
  const activeKey = matchMenuKeys?.findLast((key) => branches.has(key));
  // 侧栏两区共用一条展开路径，路由变化后恢复按当前页面展开。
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
      // 内联菜单收起父级时仍会返回后代键，展开路径应截断到父级之前。
      setManualOpen({ activeKey, key: openedKey ?? openKeys[closedIndex - 1] });
    }
  }

  function renderMenu(items: MenuDataItem[]) {
    const hasOpenBranch = items.some(
      (item) => (item.key || item.path) === openKeys[0],
    );
    return cloneElement(defaultMenu, {
      menuData: items,
      menuProps:
        mode === 'inline'
          ? {
              ...menuProps,
              openKeys: hasOpenBranch ? openKeys : [],
              onOpenChange: handleOpenChange,
            }
          : menuProps,
    });
  }

  const pinned = pinMenus
    ? pinnedTemplateKeys.flatMap((templateKey) =>
        menuData.filter(
          (item) => item.templateKey === templateKey && item.children?.length,
        ),
      )
    : [];
  if (!pinned.length) return renderMenu(menuData);

  const regular = menuData.filter((item) => !pinned.includes(item));

  return (
    <div
      style={{ display: 'flex', flexDirection: 'column', blockSize: '100%' }}
    >
      <div style={{ flex: 1, minBlockSize: 0, overflow: 'auto' }}>
        {renderMenu(regular)}
      </div>
      {/* 限高后底部菜单单独滚动，为上方导航留出空间。 */}
      <div
        data-testid="pinned-sidebar-menu"
        style={{ flexShrink: 0, maxBlockSize: '75%', overflow: 'auto' }}
      >
        {renderMenu(pinned)}
      </div>
    </div>
  );
}

function renderSidebarMenu(defaultMenu: ReactNode, pinMenus: boolean) {
  if (
    !isValidElement<SidebarMenuElement['props']>(defaultMenu) ||
    !('menuData' in defaultMenu.props)
  ) {
    return defaultMenu;
  }

  return <SidebarMenu defaultMenu={defaultMenu} pinMenus={pinMenus} />;
}

export default renderSidebarMenu;
