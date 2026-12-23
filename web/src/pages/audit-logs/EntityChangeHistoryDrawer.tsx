import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Drawer, Popconfirm } from 'antd';
import type React from 'react';
import { useState } from 'react';
import {
  type EntityRestoreResult,
  queryEntityHistory,
  restoreEntityChange,
} from '@/abp/proModules';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import type { PropertyChangeRow } from './components/PropertyChangesTable';

interface EntityChangeHistoryItem {
  id: string;
  changeType: number;
  userName?: string;
  propertyChanges: PropertyChangeRow[];
}

import { changeTypeText } from './changeType';
import PropertyChangesTable from './components/PropertyChangesTable';

interface EntityChangeHistoryDrawerProps {
  open: boolean;
  onClose: () => void;
  entityTypeFullName?: string;
  entityId?: string;
}

const EntityChangeHistoryDrawer: React.FC<EntityChangeHistoryDrawerProps> = ({
  open,
  onClose,
  entityTypeFullName,
  entityId,
}) => {
  const access = useAccess();
  const { message } = App.useApp();

  const [propertyTarget, setPropertyTarget] = useState<PropertyChangeRow[]>();
  const [restoringId, setRestoringId] = useState<string | null>(null);

  const handleRestore = async (entityChangeId: string) => {
    if (!entityTypeFullName || !entityId || restoringId) {
      return;
    }
    setRestoringId(entityChangeId);
    try {
      const result: EntityRestoreResult = await restoreEntityChange({
        entityChangeId,
        entityId,
        entityTypeFullName,
      });
      const skippedNote = result.skippedProperties.length
        ? `，${result.skippedProperties.length} 项跳过：${result.skippedProperties
            .map((x) => x.propertyName)
            .join('、')}`
        : '';
      message.success(
        `已回滚 ${result.restoredProperties.length} 项属性${skippedNote}`,
      );
      grid.refresh();
    } finally {
      setRestoringId(null);
    }
  };

  const columns: ProColumns<EntityChangeHistoryItem>[] = [
    {
      sorter: true,
      title: '变更时间',
      dataIndex: 'changeTime',
      valueType: 'dateTime',
      width: 160,
    },
    {
      sorter: true,
      title: '变更类型',
      dataIndex: 'changeType',
      width: 80,
      render: (_, record) => changeTypeText(record.changeType),
    },
    {
      sorter: true,
      title: '操作人',
      dataIndex: 'userName',
      width: 100,
      render: (_, record) => record.userName || '-',
    },
    {
      title: '属性变更',
      dataIndex: 'propertyChanges',
      search: false,
      render: (_, record) => (
        <Button
          type="link"
          onClick={() => setPropertyTarget(record.propertyChanges)}
        >
          查看属性 ({record.propertyChanges.length})
        </Button>
      ),
    },
    ...(access.canRestoreEntityChange
      ? [
          {
            fixed: 'right' as const,
            title: '操作',
            width: 80,
            render: (_dom: unknown, record: EntityChangeHistoryItem) =>
              record.changeType === 1 ? (
                <Popconfirm
                  title="回滚此变更？"
                  description="会把该次变更涉及的属性恢复为变更前的值，回滚本身会生成一条新的变更记录。"
                  onConfirm={() => handleRestore(record.id)}
                >
                  <Button
                    size="small"
                    type="link"
                    disabled={restoringId === record.id}
                  >
                    回滚
                  </Button>
                </Popconfirm>
              ) : null,
          },
        ]
      : []),
  ];
  const grid = useProQuery<EntityChangeHistoryItem>(
    (input, signal) =>
      entityId && entityTypeFullName
        ? queryEntityHistory(entityTypeFullName, entityId, input, signal)
        : Promise.resolve({ items: [], totalCount: 0 }),
    {
      name: '实体变更历史',
      columns,
      kinds: { changeType: 'number' },
      scope: JSON.stringify([entityTypeFullName, entityId]),
    },
  );

  return (
    <Drawer
      title={`实体变更历史 - ${entityTypeFullName?.split('.').pop()} (${entityId})`}
      open={open}
      onClose={onClose}
      size={720}
      destroyOnHidden
    >
      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<EntityChangeHistoryItem>
        {...listDefaults}
        aria-label="实体变更历史"
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />

      <Drawer
        open={!!propertyTarget}
        onClose={() => setPropertyTarget(undefined)}
        title="属性变更"
        size={640}
        destroyOnHidden
      >
        <PropertyChangesTable propertyChanges={propertyTarget} />
      </Drawer>
    </Drawer>
  );
};

export default EntityChangeHistoryDrawer;
