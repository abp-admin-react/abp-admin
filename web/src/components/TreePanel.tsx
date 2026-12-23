import { Button, Space, Tree, type TreeProps } from 'antd';
import type { DataNode } from 'antd/es/tree';
import type React from 'react';
import { useEffect, useMemo, useState } from 'react';

type TreePanelProps = Omit<
  TreeProps,
  'height' | 'expandedKeys' | 'onExpand' | 'onCheck'
> & {
  height?: number;
  expandAllOnDataReady?: boolean;
  toolbarExtra?: React.ReactNode;
  onCheckAll?: (allKeys: React.Key[]) => void;
  onClearAll?: () => void;
  onCheck?: (checkedKeys: React.Key[]) => void;
};

function collectTreeKeys(
  nodes: DataNode[],
  acc: React.Key[] = [],
): React.Key[] {
  for (const node of nodes) {
    acc.push(node.key);
    if (node.children?.length) collectTreeKeys(node.children, acc);
  }
  return acc;
}

const TreePanel: React.FC<TreePanelProps> = ({
  height = 420,
  expandAllOnDataReady,
  toolbarExtra,
  onCheckAll,
  onClearAll,
  onCheck,
  treeData,
  ...treeRest
}) => {
  const allKeys = useMemo(
    () => collectTreeKeys((treeData as DataNode[]) ?? []),
    [treeData],
  );
  const [expandedKeys, setExpandedKeys] = useState<React.Key[]>(() =>
    expandAllOnDataReady ? allKeys : [],
  );

  useEffect(() => {
    if (expandAllOnDataReady) {
      setExpandedKeys(allKeys);
    }
  }, [allKeys, expandAllOnDataReady]);

  const allExpanded =
    allKeys.length > 0 && expandedKeys.length >= allKeys.length;

  return (
    <div
      style={{
        border: '1px solid rgba(0,0,0,0.06)',
        borderRadius: 8,
        padding: 8,
      }}
    >
      <Space size={4} style={{ marginBottom: 6 }}>
        {onCheckAll && (
          <Button size="small" type="link" onClick={() => onCheckAll(allKeys)}>
            全选
          </Button>
        )}
        {onClearAll && (
          <Button size="small" type="link" onClick={onClearAll}>
            清空
          </Button>
        )}
        <Button
          size="small"
          type="link"
          onClick={() => setExpandedKeys(allExpanded ? [] : allKeys)}
        >
          {allExpanded ? '折叠全部' : '展开全部'}
        </Button>
        {toolbarExtra && <span style={{ marginLeft: 8 }}>{toolbarExtra}</span>}
      </Space>
      <div style={{ height, overflow: 'auto' }}>
        <Tree
          treeData={treeData}
          expandedKeys={expandedKeys}
          onExpand={(keys) => setExpandedKeys(keys)}
          onCheck={(keys) => {
            const next = Array.isArray(keys) ? keys : keys.checked;
            onCheck?.(next);
          }}
          {...treeRest}
        />
      </div>
    </div>
  );
};

export default TreePanel;
