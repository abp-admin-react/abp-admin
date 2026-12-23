import { Alert, Table, type TableColumnsType, Tag } from 'antd';
import { useEffect, useState } from 'react';
import { type FinPostingRuleDto, getPostingRules } from '@/abp/finance';
import { FinanceStateView, useFinanceLoad } from '@/components/FinanceState';
import { localSorter } from '@/components/table/localValues';
import { useLocalRows } from '@/components/table/useLocalRows';

export function FinancePostingRules() {
  const load = useFinanceLoad();
  const [rules, setRules] = useState<FinPostingRuleDto[]>([]);
  const { guard, nonce } = load;
  useEffect(() => {
    let active = true;
    void guard(() => getPostingRules()).then((page) => {
      if (active) setRules(page?.items ?? []);
    });
    return () => {
      active = false;
    };
  }, [guard, nonce]);
  const columns: TableColumnsType<FinPostingRuleDto> = [
    {
      sorter: localSorter('bizType'),
      title: 'BizType',
      dataIndex: 'bizType',
      width: 140,
    },
    {
      sorter: localSorter('phase'),
      title: 'Phase',
      dataIndex: 'phase',
      width: 120,
    },
    {
      sorter: localSorter('version', 'number'),
      title: '版本',
      dataIndex: 'version',
      width: 70,
    },
    {
      sorter: localSorter('status'),
      title: '状态',
      dataIndex: 'status',
      width: 90,
      render: (_, r) => <Tag color="green">{r.status}</Tag>,
    },
    {
      sorter: localSorter('debitAccountCode'),
      title: '借方科目',
      dataIndex: 'debitAccountCode',
      width: 110,
    },
    {
      sorter: localSorter('creditAccountCode'),
      title: '贷方科目',
      dataIndex: 'creditAccountCode',
      width: 110,
    },
    {
      sorter: localSorter('summary'),
      title: '说明',
      dataIndex: 'summary',
      ellipsis: true,
    },
  ];
  const grid = useLocalRows<FinPostingRuleDto>(rules, {
    name: '过账规则',
    columns,
    kinds: { version: 'number' },
    keywordFields: [
      'bizType',
      'phase',
      'status',
      'summary',
      'debitAccountCode',
      'creditAccountCode',
    ],
  });
  return (
    <>
      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        title="本阶段只读：改规则走配置发布，管理端不提供编辑。"
      />
      <FinanceStateView
        state={load.state}
        errorText={load.errorText}
        onRetry={load.retry}
      >
        <div className="admin-table-toolbar">{grid.searchBox}</div>
        <Table<FinPostingRuleDto>
          size="middle"
          scroll={{ x: 'max-content' }}
          aria-label="过账规则"
          rowKey="id"
          columns={columns}
          dataSource={grid.dataSource}
          pagination={{ defaultPageSize: 20, hideOnSinglePage: true }}
        />
      </FinanceStateView>
    </>
  );
}
