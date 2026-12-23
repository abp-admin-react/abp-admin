import { FolderOpenOutlined } from '@ant-design/icons';
import { useIntl } from '@umijs/max';
import { Button, Tree } from 'antd';
import type React from 'react';
import { useCallback, useEffect, useState } from 'react';
import { getFileList } from '@/services/fileManagement';
import { type DirNode, toDirNode, updateTreeData } from './utils';

const DirectoryTreePanel: React.FC<{
  currentDirId: string | undefined;
  onSelect: (dirId: string | undefined, dirName: string) => void;
}> = ({ currentDirId, onSelect }) => {
  const intl = useIntl();
  const [treeData, setTreeData] = useState<DirNode[]>([]);
  const rootLabel = intl.formatMessage({ id: 'pages.files.rootDir' });

  useEffect(() => {
    getFileList({ directoryOnly: true, maxResultCount: 1000 })
      .then((res) =>
        setTreeData((res.items || []).map((item) => toDirNode(item))),
      )
      .catch(() => undefined);
  }, []);

  const onLoadData = useCallback((node: DirNode): Promise<void> => {
    if (node.children && node.children.length > 0) {
      return Promise.resolve();
    }
    return getFileList({
      parentId: node.key,
      directoryOnly: true,
      maxResultCount: 1000,
    })
      .then((res) => {
        const children = (res.items || []).map((item) =>
          toDirNode(item, node.path),
        );
        setTreeData((origin) => updateTreeData(origin, node.key, children));
      })
      .catch(() => undefined);
  }, []);

  return (
    <>
      <Tree
        showIcon
        blockNode
        treeData={treeData}
        loadData={onLoadData}
        selectedKeys={currentDirId ? [currentDirId] : []}
        icon={<FolderOpenOutlined />}
        titleRender={(node) => <span>{node.title as React.ReactNode}</span>}
        onSelect={(keys, info) => {
          if (keys.length === 0) {
            onSelect(undefined, rootLabel);
          } else {
            onSelect(
              String(keys[0]),
              info.node.path || String(info.node.title || ''),
            );
          }
        }}
      />
      <Button
        type="link"
        size="small"
        onClick={() => onSelect(undefined, rootLabel)}
      >
        {intl.formatMessage({ id: 'pages.files.tree.backToRoot' })}
      </Button>
    </>
  );
};

export default DirectoryTreePanel;
