import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { useQueryClient } from '@tanstack/react-query';
import { useAccess } from '@umijs/max';
import { App, Button, Popconfirm, Tag } from 'antd';
import type React from 'react';
import {
  type DataDictionaryListItem,
  deleteDataDictionary,
  queryDataDictionaries,
} from '@/abp/dataDictionary';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { dictionaryQueryKey } from '@/hooks/useDictionary';
import DictionaryForm from './DictionaryForm';

interface DictionaryListProps {
  selectedId?: string;
  onSelect: (dictionary?: DataDictionaryListItem) => void;
}

const DictionaryList: React.FC<DictionaryListProps> = ({
  selectedId,
  onSelect,
}) => {
  const { message } = App.useApp();
  const access = useAccess();
  const queryClient = useQueryClient();

  const columns: ProColumns<DataDictionaryListItem>[] = [
    {
      sorter: true,
      title: '编码',
      dataIndex: 'code',
      ellipsis: true,
      render: (_, row) => (
        <Button type="link" size="small" aria-pressed={selectedId === row.id}>
          {row.code}
        </Button>
      ),
    },
    { sorter: true, title: '显示名', dataIndex: 'displayText' },
    {
      sorter: true,
      title: '静态',
      dataIndex: 'isStatic',
      width: 64,
      render: (_, record) =>
        record.isStatic ? <Tag color="blue">静态</Tag> : <Tag>可编辑</Tag>,
    },
    {
      fixed: 'right' as const,
      title: '操作',
      onCell: () => ({ onClick: (event) => event.stopPropagation() }),
      valueType: 'option',
      width: 110,
      render: (_, record) => [
        access.canUpdateDataDictionary ? (
          <DictionaryForm
            key="edit"
            title={`编辑字典 - ${record.code ?? ''}`}
            trigger={
              <Button type="link" size="small" style={{ paddingInline: 0 }}>
                编辑
              </Button>
            }
            initialValues={record}
            onSuccess={() => grid.refresh()}
          />
        ) : null,
        access.canDeleteDataDictionary && !record.isStatic ? (
          <Popconfirm
            key="delete"
            title={`确认删除字典「${record.displayText ?? record.code}」？`}
            onConfirm={async () => {
              try {
                await deleteDataDictionary(record.code ?? '');
                if (selectedId === record.id) onSelect();
                await queryClient.invalidateQueries({
                  queryKey: dictionaryQueryKey(record.code),
                });
                message.success('已删除');
                grid.refresh();
              } catch (e) {
                message.error(
                  e instanceof Error && e.message
                    ? e.message
                    : '删除失败，请重试',
                );
              }
            }}
          >
            <Button
              type="link"
              size="small"
              style={{ paddingInline: 0 }}
              danger
            >
              删除
            </Button>
          </Popconfirm>
        ) : null,
      ],
    },
  ];

  const grid = useProQuery<DataDictionaryListItem>(queryDataDictionaries, {
    name: '字典',
    remember: true,
    columns,
    kinds: { isStatic: 'boolean' },
  });

  return (
    <>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {access.canCreateDataDictionary && (
          <DictionaryForm
            title="新建字典"
            trigger={<Button type="primary">新建字典</Button>}
            onSuccess={() => grid.refresh()}
          />
        )}
      </div>
      <ProTable<DataDictionaryListItem>
        {...listDefaults}
        aria-label="字典"
        rowKey={(data) => String(data.id ?? data.code)}
        columns={columns}
        {...grid.queryProps}
        rowClassName={(record) =>
          record.id === selectedId ? 'ant-table-row-selected' : ''
        }
        onRow={(record) => ({
          style: { cursor: 'pointer' },
          onClick: () => onSelect(record),
        })}
      />
    </>
  );
};

export default DictionaryList;
