import { type MenuDataItem, RouteContext } from '@ant-design/pro-components';
import { useContext, useMemo } from 'react';

export function useMenuPaths() {
  const { menuData } = useContext(RouteContext);
  return useMemo(() => {
    const paths = new Set<string>();
    function visit(items: MenuDataItem[]) {
      for (const item of items) {
        if (item.hideInMenu) continue;
        if (item.path) paths.add(item.path);
        if (item.children && !item.hideChildrenInMenu) visit(item.children);
      }
    }
    visit(menuData ?? []);
    return paths;
  }, [menuData]);
}
