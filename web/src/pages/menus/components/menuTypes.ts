import type React from 'react';
import { MENU_TYPE, type MenuTreeDto, type MenuTypeValue } from '@/abp/menus';

export type MenuFormValues = {
  parentId?: string | null;
  type: number;
  title: string;
  name?: string;
  path?: string;
  icon?: string;
  orderNo: number;
  permissionName?: string;
  isHide: boolean;
  isEnabled: boolean;
  remark?: string;
};

export type MenuEditTarget =
  | {
      mode: 'create';
      type?: MenuTypeValue;
      parent?: MenuTreeDto;
      copyOf?: MenuTreeDto;
    }
  | { mode: 'edit'; node: MenuTreeDto };

export type TreeSelectNode = {
  title: React.ReactNode;
  value: string;
  disabled?: boolean;
  children: TreeSelectNode[];
};

export function buildPermissionTreeData(
  options: {
    name: string;
    displayName: string;
    parentName?: string | null;
  }[],
): TreeSelectNode[] {
  const nodes = new Map<string, TreeSelectNode>();
  for (const opt of options) {
    nodes.set(opt.name, {
      title: `${opt.displayName} (${opt.name})`,
      value: opt.name,
      children: [],
    });
  }
  const roots: TreeSelectNode[] = [];
  for (const opt of options) {
    const node = nodes.get(opt.name);
    if (!node) continue;
    const parent = opt.parentName ? nodes.get(opt.parentName) : undefined;
    if (parent) {
      parent.children.push(node);
    } else {
      roots.push(node);
    }
  }
  return roots;
}

export function toMenuTreeSelectData(
  tree: MenuTreeDto[],
  excludeId?: string,
): TreeSelectNode[] {
  const parents: TreeSelectNode[] = [];
  for (const node of tree) {
    if (node.id === excludeId) continue;
    const selectable =
      node.type === MENU_TYPE.Catalog ||
      node.children.some((child) => child.id === excludeId);
    const children = toMenuTreeSelectData(node.children, excludeId);
    if (selectable || children.length) {
      parents.push({
        title: node.title,
        value: node.id,
        disabled: !selectable,
        children,
      });
    }
  }
  return parents;
}
