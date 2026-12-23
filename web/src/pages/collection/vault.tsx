import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess } from '@umijs/max';
import { Card, Typography } from 'antd';
import { useEffect } from 'react';
import { businessGridQueries } from '@/abp/businessGrid';
import type { VaultCheckListDto } from '@/abp/chainAdmin';
import { onChainVaultCheck } from '@/abp/chainSignalR';
import { pageBreadcrumb } from '@/components/PageHelp';
import { formatUtc } from '@/components/table/fields';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import ChainConnectionTag from './ChainConnectionTag';
import VaultReconciliationTag from './VaultReconciliationTag';

const { Text } = Typography;

export default function VaultPage({
  embedded = false,
}: {
  embedded?: boolean;
} = {}) {
  const access = useAccess();

  const columns: ProColumns<VaultCheckListDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '代币',
      dataIndex: 'symbol',
      width: 80,
    },
    {
      sorter: { multiple: 99 },
      title: '核对结论',
      dataIndex: 'status',
      width: 112,
      render: (_: unknown, row: VaultCheckListDto) => (
        <VaultReconciliationTag status={row.reconciliationStatus} />
      ),
    },
    {
      sorter: { multiple: 98 },
      title: '核对后差额',
      dataIndex: 'reconciledDifference',
      width: 160,
      align: 'right' as const,
      render: (_, row) => (
        <Text
          type={row.reconciliationStatus === 'Shortfall' ? 'danger' : undefined}
        >
          {row.reconciledDifference ?? '—'}
        </Text>
      ),
    },
    {
      sorter: { multiple: 97 },
      title: '储备钱包余额',
      dataIndex: 'vaultBalance',
      width: 160,
      align: 'right' as const,
      render: (_, row) => (
        <Text style={{ fontFamily: 'monospace' }}>{row.vaultBalance}</Text>
      ),
    },
    {
      sorter: { multiple: 96 },
      title: '用户余额合计',
      dataIndex: 'userTotal',
      width: 160,
      align: 'right' as const,
      render: (_, row) => (
        <Text style={{ fontFamily: 'monospace' }}>{row.userTotal}</Text>
      ),
    },
    {
      sorter: { multiple: 95 },
      title: '原始差额',
      dataIndex: 'difference',
      width: 160,
      align: 'right' as const,
      render: (_, row) => <Text>{row.difference}</Text>,
    },
    {
      sorter: { multiple: 94 },
      title: '已到账待记账',
      dataIndex: 'pendingCredit',
      width: 160,
    },
    {
      sorter: { multiple: 93 },
      title: '参考区块后记账',
      dataIndex: 'postedAfterBlock',
      width: 170,
    },
    {
      sorter: { multiple: 92 },
      title: '参考区块',
      dataIndex: 'referenceBlock',
      width: 135,
    },
    {
      sorter: { multiple: 91 },
      title: '核对金库地址',
      dataIndex: 'referenceVaultAddress',
      width: 380,
      render: (_, row) =>
        row.referenceVaultAddress ? (
          <Text copyable>{row.referenceVaultAddress}</Text>
        ) : (
          '—'
        ),
    },
    {
      sorter: { multiple: 90 },
      render: (_, row) => formatUtc(row.checkedAt),
      title: '核对时间（UTC）',
      dataIndex: 'checkedAt',
      width: 180,
    },
  ];

  const vaultGrid = useProQuery<VaultCheckListDto>(businessGridQueries.vault, {
    name: '金库核对',
    remember: true,
    columns,
    kinds: {
      checkedAt: 'date',
      vaultBalance: 'decimal',
      userTotal: 'decimal',
      difference: 'decimal',
      reconciledDifference: 'decimal',
      pendingCredit: 'decimal',
      postedAfterBlock: 'decimal',
      referenceBlock: 'number',
    },
  });
  const { refresh } = vaultGrid;
  useEffect(() => {
    let timer: ReturnType<typeof setTimeout>;
    const unsubscribe = onChainVaultCheck(() => {
      clearTimeout(timer);
      timer = setTimeout(refresh, 300);
    });
    return () => {
      clearTimeout(timer);
      unsubscribe();
    };
  }, [refresh]);
  const content = (
    <Card title="核对记录" extra={<ChainConnectionTag />}>
      <div className="admin-table-toolbar">{vaultGrid.searchBox}</div>
      <ProTable<VaultCheckListDto>
        {...listDefaults}
        aria-label="金库核对"
        rowKey="id"
        columns={columns}
        {...vaultGrid.queryProps}
      />
    </Card>
  );
  if (embedded) return content;
  return (
    <PageContainer
      title="储备余额核对"
      breadcrumb={pageBreadcrumb(
        '钱包与链网',
        '储备余额核对',
        '对照链上储备和账面余额，找出需要核查的差异。',
      )}
      extra={
        access.canViewCollections && (
          <Link to="/collection/dashboard">返回链上监控</Link>
        )
      }
    >
      {content}
    </PageContainer>
  );
}
