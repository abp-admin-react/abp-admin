import type { TreeDataNode } from 'antd';

export type DirNode = TreeDataNode & {
  key: string;
  path?: string;
  children?: DirNode[];
  isLeaf?: boolean;
};

export function toDirNode(item: API.FileInfoDto, parentPath = ''): DirNode {
  return {
    key: item.id || '',
    title: item.fileName,
    path: [parentPath, item.fileName].filter(Boolean).join(' / '),
    isLeaf: !item.hasSubdirectories,
    children: item.hasSubdirectories ? [] : undefined,
  };
}

export function parseAllowedExtensions(
  config?: API.PublicFileContainerConfiguration,
): string[] {
  if (!config?.fileExtensionsConfiguration) return [];
  return Object.keys(config.fileExtensionsConfiguration).map((e) =>
    e.toLowerCase(),
  );
}

export function updateTreeData(
  list: DirNode[],
  key: string,
  children: DirNode[],
): DirNode[] {
  return list.map((node) => {
    if (node.key === key) {
      return { ...node, children };
    }
    if (node.children) {
      return {
        ...node,
        children: updateTreeData(node.children, key, children),
      };
    }
    return node;
  });
}

export function formatByteSize(size?: number): string {
  if (size == null) return '-';
  if (size < 1024) return `${size} B`;
  if (size < 1024 * 1024) return `${(size / 1024).toFixed(1)} KB`;
  if (size < 1024 * 1024 * 1024) return `${(size / 1024 / 1024).toFixed(1)} MB`;
  return `${(size / 1024 / 1024 / 1024).toFixed(2)} GB`;
}
