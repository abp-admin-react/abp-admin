import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess } from '@umijs/max';
import {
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
  getDepositOrders,
  getSweepTasks,
  retrySweepTask,
  SWEEP_STATUS_LABELS,
  type SweepTaskListDto,
} from '@/abp/chainAdmin';
import { onChainSweepChanged } from '@/abp/chainSignalR';
import { formatUtc } from '@/components/table/fields';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import ChainConnectionTag from './ChainConnectionTag';
import { uuidPattern } from '@/utils/uuid';
import { RecordFocus } from './record-focus';
import { depositRecordsForSweepUrl } from './record-links';
import { useChainRecordRefresh } from './use-chain-record-refresh';

const { Text } = Typography;

export default function SweepsPage({
  embedded = false,
  initialStatus,
  depositId,
  sweepTaskId,
}: {
  embedded?: boolean;
  initialStatus?: string;
  depositId?: string;
  sweepTaskId?: string;
} = {}) {
  const { message } = App.useApp();
  const access = useAccess();
  const [data, setData] = useState<SweepTaskListDto[]>([]);
  const focusId = sweepTaskId ?? depositId;
  const invalidId = !!focusId && !uuidPattern.test(focusId);
  const [loading, setLoading] = useState(!!focusId && !invalidId);
  const [loadFailed, setLoadFailed] = useState(false);
  const [statusFilter, setStatusFilter] = useState(
    initialStatus && Object.hasOwn(SWEEP_STATUS_LABELS, initialStatus)
      ? initialStatus
      : undefined,
  );
  const [retryingId, setRetryingId] = useState<string | null>(null);
  const latestRequest = useRef(0);

  const doRetry = async (row: SweepTaskListDto) => {
    setRetryingId(row.id);
    try {
      await retrySweepTask(row.id);
      message.success('已拉回队列（下一轮归集接管）');
      reload();
    } catch {} finally {
      setRetryingId(null);
    }
  };

  const columns: ProColumns<SweepTaskListDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '代币',
      dataIndex: 'symbol',
      width: 70,
    },
    {
      sorter: { multiple: 99 },
      title: '金额',
      dataIndex: 'amount',
      width: 110,
      align: 'right' as const,
    },
    {
      sorter: { multiple: 98 },
      title: '状态',
      dataIndex: 'status',
      search: false,
      width: 100,
      render: (_, row) => {
        const cfg = SWEEP_STATUS_LABELS[row.status] ?? {
          color: 'default',
          text: row.status,
        };
        return <Tag color={cfg.color}>{cfg.text}</Tag>;
      },
    },
    {
      sorter: { multiple: 97 },
      title: '用户地址',
      dataIndex: 'address',
      width: 150,
      ellipsis: true,
      render: (_, row) => (
        <Tooltip title={row.address}>
          <Text
            style={{ fontFamily: 'monospace', fontSize: 11 }}
          >{`${row.address.slice(0, 8)}...${row.address.slice(-6)}`}</Text>
        </Tooltip>
      ),
    },
    {
      sorter: { multiple: 96 },
      title: 'HD索引',
      dataIndex: 'addressIndex',
      width: 70,
      align: 'center' as const,
    },
    {
      sorter: { multiple: 95 },
      title: '归集哈希',
      dataIndex: 'txHash',
      width: 160,
      ellipsis: true,
      render: (_, row) =>
        row.txHash ? (
          <Text
            copyable={{ text: row.txHash }}
            style={{ fontFamily: 'monospace', fontSize: 11 }}
          >{`${row.txHash.slice(0, 10)}...${row.txHash.slice(-6)}`}</Text>
        ) : (
          '-'
        ),
    },
    {
      sorter: { multiple: 94 },
      title: 'Nonce',
      dataIndex: 'nonceUsed',
      width: 70,
      render: (_, row) => row.nonceUsed ?? '-',
    },
    {
      sorter: { multiple: 93 },
      title: '可重试',
      dataIndex: 'retryable',
      width: 70,
      render: (_, row) =>
        row.status === 'Failed' ? (
          <Tag color={row.retryable ? 'orange' : 'red'}>
            {row.retryable ? '是' : '仅人工'}
          </Tag>
        ) : (
          '-'
        ),
    },
    {
      sorter: { multiple: 92 },
      title: '失败原因',
      dataIndex: 'failReason',
      width: 200,
      ellipsis: true,
      render: (_, row) => row.failReason ?? '-',
    },
    {
      sorter: { multiple: 91 },
      render: (_, row) => formatUtc(row.statusChangedAt),
      title: '状态变更（UTC）',
      dataIndex: 'statusChangedAt',
      width: 180,
    },
    ...(access.canAdminNetwork || access.canViewDepositRecords
      ? [
          {
            fixed: 'right' as const,
            title: '操作',
            width: 165,
            render: (_: unknown, row: SweepTaskListDto) => (
              <Space wrap>
                {access.canViewDepositRecords && (
                  <Link to={depositRecordsForSweepUrl(row.id)}>相关充值</Link>
                )}
                {access.canAdminNetwork && row.status === 'Failed' && (
                  <Popconfirm
                    title={`重试归集任务（${row.amount} ${row.symbol}）？${row.retryable ? '' : '该失败为「仅人工」类型，请先确认失败原因已排除。'}`}
                    onConfirm={() => doRetry(row)}
                    okText="重试"
                    cancelText="取消"
                  >
                    <Button
                      size="small"
                      type="primary"
                      loading={retryingId === row.id}
                    >
                      重试
                    </Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]
      : []),
  ];

  const sweepsGridScope = gridScope({
    sweepTaskId: focusId ? data[0]?.id : undefined,
    status: focusId ? undefined : statusFilter,
  });

  const sweepsGrid = useProQuery<SweepTaskListDto>(businessGridQueries.sweeps, {
    scope: sweepsGridScope,
    name: '归集任务',
    remember: true,
    columns,
    kinds: {
      statusChangedAt: 'date',
      amount: 'decimal',
      addressIndex: 'number',
      nonceUsed: 'number',
      retryable: 'boolean',
    },

    enabled: !focusId,
  });

  const { refresh } = sweepsGrid;
  const reload = useCallback(
    async (background = false) => {
      if (invalidId) return;
      if (!focusId) return refresh();
      const request = ++latestRequest.current;
      if (!background) {
        setLoading(true);
        setLoadFailed(false);
      }
      try {
        let taskId = sweepTaskId;
        if (!taskId && depositId) {
          const deposits = await getDepositOrders({
            skipCount: 0,
            maxResultCount: 1,
            depositId,
          });
          if (request !== latestRequest.current) return;
          taskId =
            deposits.items.find(
              (row) => row.id.toLowerCase() === depositId.toLowerCase(),
            )?.sweepTaskId ?? undefined;
          if (!taskId) {
            setData([]);

            return;
          }
        }
        const result = await getSweepTasks({
          skipCount: 0,
          maxResultCount: 1,
          ...(taskId && { sweepTaskId: taskId }),
        });
        if (request !== latestRequest.current) return;
        const rows = taskId
          ? result.items.filter(
              ({ id }) => id.toLowerCase() === taskId.toLowerCase(),
            )
          : result.items;
        setData(rows);
      } catch {
        if (focusId && !background && request === latestRequest.current)
          setLoadFailed(true);
      } finally {
        if (request === latestRequest.current) setLoading(false);
      }
    },
    [refresh, depositId, focusId, invalidId, sweepTaskId],
  );

  useEffect(() => {
    if (focusId) void reload();
  }, [focusId, reload]);
  useChainRecordRefresh(reload, onChainSweepChanged);

  const content = (
    <Card title="归集任务" extra={<ChainConnectionTag />}>
      {focusId && (
        <RecordFocus
          kind="归集任务"
          listPath="/web3/operations?view=sweeps"
          invalid={invalidId}
          failed={loadFailed}
          loading={loading}
          reload={reload}
          summary={
            data[0] && (
              <Text copyable={{ text: data[0].id }}>任务 ID {data[0].id}</Text>
            )
          }
        />
      )}
      {(!focusId || data[0]) && (
        <>
          <div className="admin-table-toolbar">
            {!focusId && sweepsGrid.searchBox}
            {!focusId && (
              <Select
                aria-label="归集任务状态"
                placeholder="状态"
                allowClear
                style={{ width: 120 }}
                value={statusFilter}
                onChange={setStatusFilter}
                options={Object.entries(SWEEP_STATUS_LABELS).map(
                  ([value, cfg]) => ({ value, label: cfg.text }),
                )}
              />
            )}
          </div>
          <ProTable<SweepTaskListDto>
            {...listDefaults}
            aria-label="归集任务"
            rowKey="id"
            columns={columns}
            key={focusId}
            {...(focusId
              ? { dataSource: data, pagination: false as const }
              : sweepsGrid.queryProps)}
          />
        </>
      )}
    </Card>
  );
  return embedded ? (
    content
  ) : (
    <PageContainer title="充值归集任务">{content}</PageContainer>
  );
}
