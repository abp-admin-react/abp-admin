import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useModel } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Card,
  Popconfirm,
  Select,
  Space,
  Tag,
  Tooltip,
  Typography,
} from 'antd';
import { useCallback, useEffect, useRef, useState } from 'react';
import { businessGridQueries, gridScope } from '@/abp/businessGrid';
import {
  approveLargeDeposit,
  DEPOSIT_STATUS_LABELS,
  type DepositOrderListDto,
  depositStatusLabel,
  getDepositOrders,
} from '@/abp/chainAdmin';
import { onChainDepositChanged } from '@/abp/chainSignalR';
import { formatUtc } from '@/components/table/fields';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { userIdColumn } from '@/components/UserNameWithId';

import { depositVouchersUrl } from '@/pages/finance/vouchers/navigation';
import ChainConnectionTag from './ChainConnectionTag';
import { uuidPattern } from '@/utils/uuid';
import { RecordFocus } from './record-focus';
import {
  depositRecordUrl,
  memberFundsUrl,
  sweepTaskUrl,
  topUpOrderRecordsUrl,
} from './record-links';
import { useChainRecordRefresh } from './use-chain-record-refresh';

const { Text } = Typography;
const DEPOSIT_LIST_PATH = '/operations/payments?view=deposits';

export default function DepositsPage({
  embedded = false,
  depositId,
  initialStatus,
  sweepTaskId,
  rulesHref = '/operations/payments?view=deposits&settings=deposit',
}: {
  embedded?: boolean;
  depositId?: string;
  initialStatus?: string;
  sweepTaskId?: string;
  rulesHref?: string;
} = {}) {
  const { message } = App.useApp();
  const access = useAccess();
  const { initialState } = useModel('@@initialState');
  const currentUserId = initialState?.currentUser?.userid;
  const [data, setData] = useState<DepositOrderListDto[]>([]);
  const focused = depositId !== undefined;
  const invalidId = focused && !uuidPattern.test(depositId);
  const invalidSweepId =
    !focused && sweepTaskId !== undefined && !uuidPattern.test(sweepTaskId);
  const [loading, setLoading] = useState(focused && !invalidId);
  const [loadFailed, setLoadFailed] = useState(false);
  const [statusFilter, setStatusFilter] = useState(initialStatus);
  const [symbolFilter, setSymbolFilter] = useState<string | undefined>();
  const latestRequest = useRef(0);

  const renderStatus = (row: DepositOrderListDto) => {
    const config = depositStatusLabel(row);
    return <Tag color={config.color}>{config.text}</Tag>;
  };

  const columns: ProColumns<DepositOrderListDto>[] = [
    ...(!focused
      ? [
          {
            sorter: { multiple: 100 },
            title: '充值单号',
            dataIndex: 'id',
            width: 120,
            render: (_: unknown, row: DepositOrderListDto) => (
              <Link
                to={depositRecordUrl(row.id)}
                aria-label={`查看充值单 ${row.id}`}
              >
                {row.id.slice(0, 8)}…
              </Link>
            ),
          },
        ]
      : []),
    {
      sorter: { multiple: 99 },
      title: '交易哈希',
      dataIndex: 'txHash',
      width: 180,
      ellipsis: true,
      render: (_, row) => (
        <Tooltip title={row.txHash}>
          <Text
            copyable={{ text: row.txHash }}
            style={{ fontFamily: 'monospace', fontSize: 12 }}
          >{`${row.txHash.slice(0, 12)}...${row.txHash.slice(-6)}`}</Text>
        </Tooltip>
      ),
    },
    {
      sorter: { multiple: 98 },
      title: 'Log#',
      dataIndex: 'logIndex',
      width: 60,
      align: 'center' as const,
    },
    userIdColumn(97),
    {
      sorter: { multiple: 96 },
      title: '网络',
      dataIndex: 'networkName',
      width: 80,
      render: (_, row) => <Tag color="cyan">{row.networkName}</Tag>,
    },
    {
      sorter: { multiple: 95 },
      title: '代币',
      dataIndex: 'symbol',
      search: false,
      width: 70,
    },
    {
      sorter: { multiple: 94 },
      title: '毛额',
      dataIndex: 'amount',
      width: 110,
      align: 'right' as const,
      render: (_, row) =>
        row.amount ?? (
          <Tooltip title={row.rawAmount}>
            <Tag color="warning">超精度</Tag>
          </Tooltip>
        ),
    },
    {
      sorter: { multiple: 93 },
      title: '手续费',
      dataIndex: 'fee',
      width: 90,
      align: 'right' as const,
      render: (_, row) => row.fee ?? '-',
    },
    {
      sorter: { multiple: 92 },
      title: '净额',
      dataIndex: 'actualAmount',
      width: 110,
      align: 'right' as const,
      render: (_, row) => row.actualAmount ?? row?.amount,
    },
    {
      sorter: { multiple: 91 },
      title: '状态',
      dataIndex: 'status',
      search: false,
      width: 120,
      render: (_, row) => renderStatus(row),
    },
    {
      sorter: { multiple: 90 },
      title: '区块',
      dataIndex: 'blockNumber',
      width: 100,
      render: (_, row) => (
        <Text style={{ fontFamily: 'monospace' }}>
          {Number(row.blockNumber).toLocaleString()}
        </Text>
      ),
    },
    {
      sorter: { multiple: 89 },
      title: '充值地址',
      dataIndex: 'toAddress',
      width: 140,
      ellipsis: true,
      render: (_, row) => (
        <Text
          style={{ fontFamily: 'monospace', fontSize: 11 }}
        >{`${row.toAddress.slice(0, 8)}...${row.toAddress.slice(-6)}`}</Text>
      ),
    },
    {
      sorter: { multiple: 88 },
      render: (_, row) => formatUtc(row.creationTime),
      title: '创建时间（UTC）',
      dataIndex: 'creationTime',
      width: 180,
    },
    ...(access.canAdminNetwork
      ? [
          {
            title: '操作',
            key: 'actions',
            width: 90,
            fixed: 'right' as const,
            render: (_: unknown, row: DepositOrderListDto) =>
              row.status === 'Confirmed' &&
              !row.sweepTaskId &&
              !row.manuallyReleased ? (
                <Popconfirm
                  title={`放行进款 ${row.amount} ${row.symbol} 进归集？`}
                  onConfirm={async () => {
                    try {
                      await approveLargeDeposit(row.id);
                      message.success('已放行入队');
                      reload();
                    } catch {}
                  }}
                >
                  <Button size="small" type="primary">
                    放行
                  </Button>
                </Popconfirm>
              ) : (
                <Text type="secondary">—</Text>
              ),
          },
        ]
      : []),
  ];

  const record = focused ? data[0] : undefined;
  const canViewTopUpOrder =
    access.canViewAllOrders ||
    (access.canViewOwnOrders &&
      currentUserId &&
      currentUserId.toLowerCase() === record?.userId.toLowerCase());
  const depositsGridScope = gridScope({
    depositId,
    sweepTaskId,
    status: focused ? undefined : statusFilter,
    symbol: focused ? undefined : symbolFilter,
  });

  const depositsGrid = useProQuery<DepositOrderListDto>(
    businessGridQueries.deposits,
    {
      scope: depositsGridScope,
      name: '充值记录',
      remember: true,
      columns,
      kinds: {
        creationTime: 'date',
        amount: 'decimal',
        fee: 'decimal',
        actualAmount: 'decimal',
        blockNumber: 'number',
        logIndex: 'number',
      },

      enabled: !focused && !invalidSweepId,
    },
  );

  const { refresh } = depositsGrid;
  const reload = useCallback(
    async (background = false) => {
      if (invalidId || invalidSweepId) return;
      if (!focused) return refresh();
      const request = ++latestRequest.current;
      if (!background) setLoading(true);
      try {
        const result = await getDepositOrders({
          skipCount: 0,
          maxResultCount: 1,
          depositId,
        });
        if (request !== latestRequest.current) return;
        const rows = focused
          ? result.items.filter(
              (item) => item.id.toLowerCase() === depositId.toLowerCase(),
            )
          : result.items;
        setData(rows);

        setLoadFailed(false);
      } catch {
        if (focused && !background && request === latestRequest.current) {
          setData([]);
          setLoadFailed(true);
        }
      } finally {
        if (request === latestRequest.current) setLoading(false);
      }
    },
    [refresh, depositId, focused, invalidId, invalidSweepId],
  );

  useEffect(() => {
    if (focused) void reload();
  }, [focused, reload]);
  useChainRecordRefresh(reload, onChainDepositChanged);

  const content = (
    <Card title="充值记录" extra={<ChainConnectionTag />}>
      {focused && (
        <RecordFocus
          kind="充值"
          listPath={DEPOSIT_LIST_PATH}
          invalid={invalidId}
          failed={loadFailed}
          loading={loading}
          reload={reload}
          summary={
            record && (
              <Space wrap>
                <Text>{record.networkName}</Text>
                <Text strong>
                  {record.amount == null
                    ? `超精度 ${record.symbol}`
                    : `${record.amount} ${record.symbol}`}
                </Text>
                {renderStatus(record)}
                <Text copyable>充值单号 {record.id}</Text>
                {record.balanceTxnId &&
                  (access.canViewMemberFunds ? (
                    <Link
                      to={memberFundsUrl(record.userId, record.balanceTxnId)}
                      aria-label={`查看充值余额流水 ${record.balanceTxnId}`}
                    >
                      查看余额流水
                    </Link>
                  ) : (
                    <Text copyable={{ text: record.balanceTxnId }}>
                      余额流水 {record.balanceTxnId}
                    </Text>
                  ))}
                {record.balanceTxnId && canViewTopUpOrder && (
                  <Link
                    to={topUpOrderRecordsUrl(
                      record.userId,
                      record.balanceTxnId,
                    )}
                    aria-label={`查看充值单 ${record.id} 的充值入账记录`}
                  >
                    查看充值入账记录
                  </Link>
                )}
                {record.sweepTaskId &&
                  (access.canViewWeb3Operations &&
                  (access.canViewCollections || access.canAdminNetwork) ? (
                    <Link
                      to={sweepTaskUrl(record.sweepTaskId)}
                      aria-label={`查看归集任务 ${record.sweepTaskId}`}
                    >
                      查看归集任务
                    </Link>
                  ) : (
                    <Text copyable={{ text: record.sweepTaskId }}>
                      归集任务 {record.sweepTaskId}
                    </Text>
                  ))}
                {record.status === 'Swept' && access.canViewFinanceVouchers && (
                  <Link
                    to={depositVouchersUrl(record.id)}
                    aria-label={`查看充值单 ${record.id} 的会计凭证`}
                  >
                    查看会计凭证
                  </Link>
                )}
              </Space>
            )
          }
        />
      )}
      {!focused && sweepTaskId !== undefined && (
        <Alert
          type={invalidSweepId ? 'warning' : 'info'}
          title={
            invalidSweepId
              ? '无效的归集任务链接'
              : `归集任务 ${sweepTaskId} 的充值记录`
          }
          action={<Link to={DEPOSIT_LIST_PATH}>查看全部充值</Link>}
          style={{ marginBottom: 12 }}
        />
      )}
      {!invalidSweepId && (!focused || record) && (
        <>
          <div className="admin-table-toolbar">
            {!focused && depositsGrid.searchBox}
            {!focused && (
              <Space wrap>
                <Select
                  aria-label="充值状态"
                  placeholder="状态"
                  allowClear
                  style={{ width: 140 }}
                  value={statusFilter}
                  onChange={setStatusFilter}
                  options={Object.entries(DEPOSIT_STATUS_LABELS).map(
                    ([value, cfg]) => ({ value, label: cfg.text }),
                  )}
                />
                <Select
                  aria-label="充值代币"
                  placeholder="代币"
                  allowClear
                  style={{ width: 100 }}
                  value={symbolFilter}
                  onChange={setSymbolFilter}
                  options={[
                    { value: 'USDT', label: 'USDT' },
                    { value: 'USDC', label: 'USDC' },
                  ]}
                />
              </Space>
            )}
          </div>
          <ProTable<DepositOrderListDto>
            {...listDefaults}
            aria-label="充值记录"
            rowKey="id"
            columns={columns}
            key={depositId}
            {...(focused
              ? { dataSource: data, pagination: false as const }
              : depositsGrid.queryProps)}
          />
        </>
      )}
    </Card>
  );
  if (embedded) return content;
  return (
    <PageContainer
      title="充值记录"
      extra={
        access.canConfigureCollectionNetwork && (
          <Link to={rulesHref}>充值规则</Link>
        )
      }
    >
      {content}
    </PageContainer>
  );
}
