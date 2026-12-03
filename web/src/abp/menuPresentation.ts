import type { MyMenuItemDto } from './menus';

export function describeMenuItem(
  item: Pick<
    MyMenuItemDto,
    'title' | 'isCustomTitle' | 'templateKey' | 'name' | 'path'
  >,
  parentLocaleKey: string,
  index: number,
  chainEnabled?: boolean,
) {
  const legacyLocaleKey = `${parentLocaleKey}.${item.name || `x${index}`}`;
  const chainHistory =
    item.path === '/web3/operations' &&
    chainEnabled === false &&
    !item.isCustomTitle;
  return {
    legacyLocaleKey,
    title: chainHistory ? '链上历史与收尾' : item.title,
    locale: chainHistory
      ? 'menu.navigation.chain-history'
      : item.isCustomTitle
        ? (false as const)
        : item.templateKey
          ? `menu.navigation.${item.templateKey}`
          : legacyLocaleKey,
  };
}

const pinnedTemplateKeys = ['financial-management', 'administration', 'system'];

export function usesPinnedSidebar(settings?: {
  layout?: string;
  splitMenus?: boolean;
}) {
  return settings?.layout !== 'top' && !settings?.splitMenus;
}

export function splitPinnedMenuItems<
  T extends {
    templateKey?: string | null;
    children?: readonly unknown[];
  },
>(items: readonly T[]) {
  const pinned = pinnedTemplateKeys.flatMap((key) =>
    items.filter((item) => item.templateKey === key && item.children?.length),
  );
  return { pinned, regular: items.filter((item) => !pinned.includes(item)) };
}
