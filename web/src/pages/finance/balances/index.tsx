import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useIntl } from '@umijs/max';
import {
  businessGridQueries,
  type LedgerBalanceGridRow,
} from '@/abp/businessGrid';
import { financeHelpHeader } from '@/components/FinanceHelp';
import { FinanceStateView, useFinanceLoad } from '@/components/FinanceState';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';

export default function BalancesPage() {
  const { formatMessage } = useIntl();
  const load = useFinanceLoad();
  const title = formatMessage({
    id: 'menu.navigation.finance-balances',
    defaultMessage: '账簿余额',
  });

  const balancesColumns: ProColumns<LedgerBalanceGridRow>[] = [
    {
      sorter: { multiple: 100 },
      title: '科目',
      dataIndex: 'ownerName',
      width: 120,
    },
    {
      sorter: { multiple: 99 },
      title: '归属',
      formItemProps: { label: '归属 ID' },
      tooltip: '按归属 ID 筛选和排序',
      dataIndex: 'ownerId',
      width: 220,
      render: (_, row) =>
        row.isUser ? (
          <UserNameWithId id={row.ownerId} name={row.userDisplayName} />
        ) : (
          row.ownerId
        ),
    },
    {
      sorter: { multiple: 98 },
      title: '币种',
      dataIndex: 'currency',
      width: 80,
    },
    {
      sorter: { multiple: 97 },
      title: '可用',
      dataIndex: 'available',
      width: 90,
    },
    { sorter: { multiple: 96 }, title: '冻结', dataIndex: 'frozen', width: 90 },
    {
      sorter: { multiple: 95 },
      title: '预收',
      dataIndex: 'prepayment',
      width: 90,
    },
    {
      sorter: { multiple: 94 },
      title: '账面余额合计',
      dataIndex: 'ledgerDerived',
      width: 100,
    },
  ];
  const balancesGrid = useProQuery<LedgerBalanceGridRow>(
    businessGridQueries.balances,
    {
      name: '账簿余额',
      remember: true,
      columns: balancesColumns,
      kinds: {
        available: 'decimal',
        frozen: 'decimal',
        prepayment: 'decimal',
        ledgerDerived: 'decimal',
      },
    },
  );
  return (
    <PageContainer {...financeHelpHeader('A7', title)}>
      <FinanceStateView
        state={load.state}
        errorText={load.errorText}
        onRetry={load.retry}
      >
        <div className="admin-table-toolbar">{balancesGrid.searchBox}</div>
        <ProTable<LedgerBalanceGridRow>
          {...listDefaults}
          aria-label="账簿余额"
          rowKey="id"
          columns={balancesColumns}
          {...balancesGrid.queryProps}
          key={load.nonce}
        />
      </FinanceStateView>
    </PageContainer>
  );
}
