import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useLocation } from '@umijs/max';
import { Select, Space, Tag } from 'antd';
import { useState } from 'react';
import { businessGridQueries, gridScope } from '@/abp/businessGrid';
import { type FinBizDocDto, isMock } from '@/abp/finance';
import { financeHelpHeader } from '@/components/FinanceHelp';
import { FinanceStateView, useFinanceLoad } from '@/components/FinanceState';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import { formatForDisplay } from '@/utils/time';
import {
  voucherBusinessTypes,
  voucherDetailsUrl,
} from '../vouchers/navigation';

function BizDocsPage() {
  const access = useAccess();
  return (
    <BizDocsList key={String(!!access.canFinanceScopeAgent)} access={access} />
  );
}

function BizDocsList({ access }: { access: ReturnType<typeof useAccess> }) {
  const { search } = useLocation();
  const sourceReference =
    new URLSearchParams(search).get('bizRefId') ?? undefined;
  const load = useFinanceLoad();
  const [isDemo, setIsDemo] = useState<boolean | null>(null);
  const [agentId, setAgentId] = useState<string | undefined>();
  const isAgentScoped = !!access.canFinanceScopeAgent;
  const mockMode = isMock();

  const bizDocsGridScope = gridScope({
    bizRefId: sourceReference,
    agentId: isAgentScoped ? undefined : agentId,
    isDemo,
  });
  const bizDocsColumns: ProColumns<FinBizDocDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '业务类型',
      dataIndex: 'bizType',
      width: 130,
      valueEnum: voucherBusinessTypes,
    },
    {
      sorter: { multiple: 99 },
      title: '业务单号',
      dataIndex: 'bizRefId',
      search: !sourceReference,
      width: 140,
    },
    {
      sorter: { multiple: 98 },
      title: '业务阶段',
      dataIndex: 'phase',
      width: 100,
    },
    {
      sorter: { multiple: 97 },
      title: '金额',
      dataIndex: 'amount',
      width: 110,
      render: (_, r) => `${r.amount} ${r.currency}`,
    },
    {
      sorter: { multiple: 96 },
      title: '状态',
      dataIndex: 'status',
      width: 100,
    },
    {
      sorter: { multiple: 95 },
      title: '代理',
      dataIndex: 'agentId',
      search: !mockMode,
      width: 100,
      hideInTable: isAgentScoped,
    },
    {
      sorter: { multiple: 94 },
      title: '演示',
      dataIndex: 'isDemo',
      search: false,
      width: 80,
      render: (_, r) =>
        r.isDemo ? <Tag color="purple">演示</Tag> : <Tag>正式</Tag>,
    },
    {
      sorter: { multiple: 93 },
      title: '时间',
      dataIndex: 'creationTime',
      render: (_: unknown, r: any) => formatForDisplay(r.creationTime),
      width: 170,
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 120,
      render: (_, row) => {
        const voucherId = mockMode ? row.voucherId : row.id;
        return access.canViewFinanceVouchers && voucherId ? (
          <Link to={voucherDetailsUrl(voucherId)}>查看会计凭证</Link>
        ) : (
          '—'
        );
      },
    },
  ];
  const bizDocsGrid = useProQuery<FinBizDocDto>(businessGridQueries.bizDocs, {
    name: '业务单据',
    remember: true,
    columns: bizDocsColumns,
    kinds: { amount: 'decimal', creationTime: 'date' },
    scope: bizDocsGridScope,
  });
  return (
    <PageContainer
      {...financeHelpHeader('A6', '凭证来源查询')}
      extra={
        access.canViewFinanceVouchers && (
          <Link to="/finance/vouchers">会计凭证</Link>
        )
      }
    >
      <FinanceStateView
        state={load.state}
        errorText={load.errorText}
        onRetry={load.retry}
      >
        <div className="admin-table-toolbar">
          {bizDocsGrid.searchBox}
          <Space wrap>
            {' '}
            {!isAgentScoped && mockMode && (
              <Select
                allowClear
                placeholder="按代理筛选"
                style={{ width: 160 }}
                value={agentId}
                onChange={(v) => {
                  setAgentId(v);
                }}
                options={[
                  { value: 'ag-1', label: '代理 ag-1' },
                  { value: 'ag-2', label: '代理 ag-2' },
                ]}
              />
            )}
            {load.ok && (
              <Select
                allowClear
                aria-label="演示单据"
                placeholder="演示单据"
                style={{ width: 140 }}
                value={isDemo === null ? undefined : isDemo ? '1' : '0'}
                onChange={(v) => {
                  setIsDemo(v === undefined ? null : v === '1');
                }}
                options={[
                  { value: '1', label: '仅演示' },
                  { value: '0', label: '排除演示' },
                ]}
              />
            )}
          </Space>
        </div>
        <ProTable<FinBizDocDto>
          {...listDefaults}
          aria-label="业务单据"
          rowKey="id"
          columns={bizDocsColumns}
          {...bizDocsGrid.queryProps}
          key={`${load.nonce}:${sourceReference ?? ''}`}
        />
      </FinanceStateView>
    </PageContainer>
  );
}

export default BizDocsPage;
